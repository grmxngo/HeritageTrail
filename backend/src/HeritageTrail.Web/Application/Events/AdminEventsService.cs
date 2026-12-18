using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

public sealed class AdminEventsService(IHeritageTrailDb db, ImageUploadService uploads)
{
    private static readonly EditResult DuplicateSlug =
        EditResult.Invalid(nameof(EventInput.Title), "A programme with this title or address already exists. Choose another.");

    public async Task<AdminEvents> ListAsync()
    {
        var events = await db.Events.Find(FilterDefinition<Event>.Empty).SortByDescending(e => e.StartDate).ToListAsync();
        var ids = await db.Interests.Find(FilterDefinition<EventInterest>.Empty).Project(i => i.EventId).ToListAsync();
        return new AdminEvents { Events = events, InterestCounts = ids.CountBy(id => id).ToDictionary() };
    }

    public async Task<Event?> FindAsync(string id) =>
        await db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();

    public async Task<AdminEventEdit> FormAsync(EventInput input)
    {
        var sites = await db.Sites.Find(FilterDefinition<HeritageSite>.Empty).ToListAsync();
        return new AdminEventEdit
        {
            Input = input,
            Sites = sites,
            CurrentPoster = input.PosterUrl,
            IsNew = string.IsNullOrWhiteSpace(input.Id)
        };
    }

    public async Task<AdminInterested?> InterestedAsync(string id)
    {
        var ev = await FindAsync(id);
        if (ev is null) return null;

        // Interests keep the sign-up order; the members are looked up by their ids in one query.
        var interests = await db.Interests.Find(i => i.EventId == id).SortBy(i => i.CreatedAt).ToListAsync();
        var userIds = interests.Select(i => i.UserId).ToList();
        var users = userIds.Count == 0
            ? new List<User>()
            : await db.Users.Find(u => userIds.Contains(u.Id)).ToListAsync();
        return new AdminInterested { Ev = ev, Interests = interests, Users = users };
    }

    public async Task<EditResult> SaveAsync(EventInput input)
    {
        var id = InputRules.CleanOptional(input.Id);
        if (id is not null && !ObjectId.TryParse(id, out _)) return EditResult.Missing;

        if (!ProgrammeTypes.IsValid(input.Type))
            return EditResult.Invalid(nameof(input.Type), "Choose one of the four programme types.");

        if (!VenueTimeZones.TryResolve(input.TimeZone, out var zone))
            return EditResult.Invalid(nameof(input.TimeZone), "Choose the time zone of the venue.");

        if (!EventInput.TryParseLocal(input.StartDate, out var startLocal))
            return EditResult.Invalid(nameof(input.StartDate), "Enter a valid start date and time.");
        if (!EventInput.TryParseLocal(input.EndDate, out var endLocal))
            return EditResult.Invalid(nameof(input.EndDate), "Enter a valid end date and time.");

        if (endLocal <= startLocal)
            return EditResult.Invalid(nameof(input.EndDate), "The end date must be after the start date.");

        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug);
        if (await db.Events.Find(e => e.Slug == slug && e.Id != id).AnyAsync())
            return DuplicateSlug;

        string? siteId = string.IsNullOrWhiteSpace(input.SiteId) ? null : input.SiteId;
        if (siteId is not null && (!ObjectId.TryParse(siteId, out _) || !await db.Sites.Find(s => s.Id == siteId).AnyAsync()))
            return EditResult.Invalid(nameof(input.SiteId), "Choose a site from the list.");

        DateTime startUtc, endUtc;
        try
        {
            startUtc = VenueTimeZones.ToUtc(startLocal, zone);
            endUtc = VenueTimeZones.ToUtc(endLocal, zone);
        }
        catch (ArgumentException)
        {
            return EditResult.Invalid(nameof(input.StartDate), "That time does not exist on this date in the venue's time zone (clocks change that night).");
        }

        string? poster = input.RemovePoster ? null : InputRules.CleanOptional(input.PosterUrl);
        string? uploadedPoster = null;
        if (input.Poster is { Length: > 0 } file)
        {
            var (url, error) = await uploads.SaveAsync(file);
            if (url is null)
                return EditResult.Invalid(nameof(input.Poster), $"{file.FileName}: {error}");
            poster = url;
            uploadedPoster = url;
        }
        else if (poster is not null && !InputRules.IsSafeMediaUrl(poster))
            return EditResult.Invalid(nameof(input.PosterUrl), "Enter a valid image address (for example /images/events/petra-by-night.jpg).");

        // Only a new form gets a generated ID. A stale edit must never recreate a deleted record.
        var key = id ?? ObjectId.GenerateNewId().ToString();
        var update = Builders<Event>.Update
            .Set(e => e.Title, input.Title.Trim())
            .Set(e => e.Slug, slug)
            .Set(e => e.Type, input.Type)
            .Set(e => e.Description, input.Description?.Trim() ?? "")
            .Set(e => e.SiteId, siteId)
            .Set(e => e.StartDate, startUtc)
            .Set(e => e.EndDate, endUtc)
            .Set(e => e.TimeZone, VenueTimeZones.Normalize(input.TimeZone))
            .Set(e => e.Venue, input.Venue?.Trim() ?? "")
            .Set(e => e.Itinerary, EventInput.ParseItinerary(input.ItineraryText))
            .Set(e => e.GuideName, InputRules.CleanOptional(input.GuideName))
            .Set(e => e.PosterUrl, poster);

        Event? previous;
        try
        {
            previous = await db.Events.FindOneAndUpdateAsync(
                item => item.Id == key, update, new FindOneAndUpdateOptions<Event> { IsUpsert = id is null });
            if (id is not null && previous is null)
            {
                await uploads.DeleteAsync(uploadedPoster);
                return EditResult.Missing;
            }
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            await uploads.DeleteAsync(uploadedPoster);
            return DuplicateSlug;
        }

        if (previous?.PosterUrl is { } oldPoster && oldPoster != poster)
        {
            await uploads.DeleteIfUnusedAsync(db, oldPoster);
        }
        return EditResult.Saved;
    }

    public async Task<bool> DeleteAsync(string id)
    {
        var ev = await FindAsync(id);
        if (ev is null) return false;
        await db.Gallery.UpdateManyAsync(g => g.RefType == "event" && g.RefId == ev.Id,
            Builders<GalleryItem>.Update.Unset(g => g.RefId));
        await db.Events.DeleteOneAsync(e => e.Id == ev.Id);
        await db.Interests.DeleteManyAsync(i => i.EventId == id);
        await uploads.DeleteIfUnusedAsync(db, ev.PosterUrl);
        return true;
    }
}
