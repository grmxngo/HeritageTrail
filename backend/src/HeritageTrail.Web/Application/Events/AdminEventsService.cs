using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

public sealed class AdminEventsService(IHeritageTrailDb db, ImageUploadService uploads, AssetCleanup cleanup, PublicationMedia media)
{
    private static readonly EditResult DuplicateSlug =
        EditResult.Invalid(nameof(EventInput.Title), "A programme with this title or address already exists. Choose another.");

    public Task<AdminEvents> ListAsync() => db.SnapshotAsync(async session =>
    {
        var events = await db.Events.Find(session, FilterDefinition<Event>.Empty).SortByDescending(e => e.StartDate).ToListAsync();
        var ids = await db.Interests.Find(session, FilterDefinition<EventInterest>.Empty).Project(i => i.EventId).ToListAsync();
        var photos = await db.ProgrammePhotos.Find(session, FilterDefinition<ProgrammePhoto>.Empty)
            .Project(p => p.EventId).ToListAsync();
        return new AdminEvents
        {
            Events = events, InterestCounts = ids.CountBy(id => id).ToDictionary(),
            PendingPhotos = photos.CountBy(id => id).ToDictionary()
        };
    });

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

        if (!EventTypes.IsValid(input.Type))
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

        var saved = id is null ? null : await FindAsync(id);
        if (id is not null)
        {
            if (saved is null) return EditResult.Missing;
            if (input.Slug != saved.Slug)
                return EditResult.Invalid(nameof(input.Slug), "The published address is permanent. Edit the display title instead.");
            if (saved.Revision != input.Revision) return EditResult.Conflict;
            if (saved.CurrentStep > 0 || await db.Interests.Find(i => i.EventId == id && i.CheckedInAt != null).AnyAsync())
                return EditResult.Error("The programme is locked after check-in. Attendance and photos are in Operations.");
        }
        if (string.IsNullOrWhiteSpace(input.Description))
            return EditResult.Invalid(nameof(input.Description), "Describe the programme before publishing.");
        if (string.IsNullOrWhiteSpace(input.Venue))
            return EditResult.Invalid(nameof(input.Venue), "Provide the venue or meeting point.");
        var itinerary = EventInput.ParseItinerary(input.ItineraryText);
        if (itinerary.Count == 0)
            return EditResult.Invalid(nameof(input.ItineraryText), "Add at least one itinerary step.");

        DateTime? meetingUtc = null;
        var earliest = startLocal;
        if (!string.IsNullOrWhiteSpace(input.MeetingTime))
        {
            if (!TimeOnly.TryParseExact(input.MeetingTime, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var time))
                return EditResult.Invalid(nameof(input.MeetingTime), "Enter the required arrival as HH:mm.");
            var local = startLocal.Date.Add(time.ToTimeSpan());
            if (local >= startLocal || zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
                return EditResult.Invalid(nameof(input.MeetingTime), "Choose a valid, unambiguous local arrival earlier than the start on the same day.");
            earliest = local;
            meetingUtc = VenueTimeZones.ToUtc(local, zone);
        }
        // A clock alone identifies a step only when the whole programme is on one day.
        // Validate the complete local instant, including DST gaps and repeated hours.
        var previous = earliest;
        foreach (var step in itinerary)
        {
            var match = System.Text.RegularExpressions.Regex.Match(step,
                @"^(?:(?<date>\d{4}-\d{2}-\d{2})\s+)?(?<clock>\d{1,2}:\d{2})(?=$|[\s–—-])");
            if (!match.Success)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(step, @"\d{1,2}:\d"))
                    return EditResult.Invalid(nameof(input.ItineraryText), "Put the time first. Use YYYY-MM-DD HH:mm for multi-day programmes.");
                continue; // A descriptive step without a clock.
            }
            var day = match.Groups["date"].Value;
            if (day.Length == 0 && startLocal.Date != endLocal.Date)
                return EditResult.Invalid(nameof(input.ItineraryText), "Give every timed step a date, for example 2030-04-10 07:00.");
            if (day.Length == 0) day = startLocal.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (!DateTime.TryParseExact(day + " " + match.Groups["clock"].Value,
                    ["yyyy-MM-dd H:mm", "yyyy-MM-dd HH:mm"], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var instant)
                || zone.IsInvalidTime(instant) || zone.IsAmbiguousTime(instant)
                || instant < previous || instant > endLocal
                || System.Text.RegularExpressions.Regex.IsMatch(step[match.Length..], @"^\s*[ap]\.?m\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return EditResult.Invalid(nameof(input.ItineraryText), "Use ordered 24-hour local times from required arrival through the end.");
            previous = instant;
        }
        if (zone.IsAmbiguousTime(startLocal) || zone.IsAmbiguousTime(endLocal))
            return EditResult.Invalid(nameof(input.StartDate), "This local time occurs twice. Choose an unambiguous time.");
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

        var postedPoster = InputRules.CleanOptional(input.PosterUrl);
        string? poster = input.RemovePoster ? null : id is null ? postedPoster : saved!.PosterUrl;
        string? uploadedPoster = null;
        if (input.Poster is { Length: > 0 } file)
        {
            var (url, error) = await uploads.SaveAsync(file);
            if (url is null)
                return EditResult.Invalid(nameof(input.Poster), $"{file.FileName}: {error}");
            poster = url;
            uploadedPoster = url;
        }
        else if (!input.RemovePoster && ((postedPoster is not null && postedPoster != poster) ||
                 (poster is not null && !await media.AvailableAsync(poster, MediaUse.Poster))))
            return EditResult.Invalid(nameof(input.PosterUrl), "Enter a valid image address (for example /images/events/petra-by-night.jpg).");

        var key = id ?? ObjectId.GenerateNewId().ToString();
        // Only creation may upsert. A stale edit must never recreate a deleted document.
        var target = Builders<Event>.Filter.Eq(item => item.Id, key);
        if (id is not null) target &= EditRevision.Matches<Event>(input.Revision);
        var update = Builders<Event>.Update
            .Inc(item => item.Revision, 1)
            .Set(e => e.Title, input.Title.Trim())
            .SetOnInsert(e => e.Slug, slug)
            .Set(e => e.Type, input.Type)
            .Set(e => e.Description, input.Description?.Trim() ?? "")
            .Set(e => e.SiteId, siteId)
            .Set(e => e.StartDate, startUtc)
            .Set(e => e.MeetingDate, meetingUtc)
            .Set(e => e.EndDate, endUtc)
            .Set(e => e.TimeZone, VenueTimeZones.Normalize(input.TimeZone))
            .Set(e => e.Venue, input.Venue?.Trim() ?? "")
            .Set(e => e.Itinerary, itinerary)
            .Set(e => e.GuideName, InputRules.CleanOptional(input.GuideName));

        // Staff concurrency advances on every save. A visitor's decision only goes stale
        // when the published programme changes. A poster replacement alone is cosmetic.
        if (saved is null || saved.Title != input.Title.Trim() || saved.Type != input.Type ||
            saved.Description != input.Description?.Trim() || saved.SiteId != siteId ||
            saved.StartDate != startUtc || saved.MeetingDate != meetingUtc || saved.EndDate != endUtc ||
            saved.TimeZone != VenueTimeZones.Normalize(input.TimeZone) || saved.Venue != input.Venue?.Trim() ||
            !saved.Itinerary.SequenceEqual(itinerary) || saved.GuideName != InputRules.CleanOptional(input.GuideName))
            update = update.Inc(item => item.AttendanceVersion, 1);

        // Keep the current poster unless the editor explicitly removes it or uploads a replacement.
        var changePoster = id is null || input.RemovePoster || uploadedPoster is not null;
        if (changePoster) update = update.Set(e => e.PosterUrl, poster);

        EditResult result;
        try
        {
            result = await db.CatalogueWriteAsync(async session =>
            {
                if (id is null && await db.AddressRetiredAsync(session, "/events/" + slug))
                    return EditResult.Invalid(nameof(input.Slug), "This address was retired. Choose a new address.");
                if (siteId is not null && !await db.Sites.Find(session, s => s.Id == siteId).AnyAsync())
                    return EditResult.Invalid(nameof(input.SiteId), "Choose a site from the list.");
                if (changePoster && uploadedPoster is null && !await cleanup.CanAttachAsync(session, poster))
                    return EditResult.Error("This upload is no longer available. Choose another file.");

                var previous = await db.Events.FindOneAndUpdateAsync(session,
                    target, update, new FindOneAndUpdateOptions<Event> { IsUpsert = id is null });
                if (id is not null && previous is null)
                    return await db.Events.Find(session, item => item.Id == id).AnyAsync()
                        ? EditResult.Conflict : EditResult.Missing;
                if (uploadedPoster is not null) await cleanup.PublishAsync(session, uploadedPoster);
                if (changePoster && previous?.PosterUrl is { } oldPoster && oldPoster != poster)
                    await cleanup.RetireAsync(session, oldPoster);
                return EditResult.Saved;
            });
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            result = DuplicateSlug;
        }
        if (result.Outcome != Outcome.Success) await cleanup.DiscardAsync(uploadedPoster);
        else await cleanup.DrainAsync();
        return result;
    }

    public async Task<EditResult> DeleteAsync(string id, long? revision)
    {
        var result = await db.CatalogueWriteAsync(async session =>
        {
            var target = Builders<Event>.Filter.Eq(e => e.Id, id) & EditRevision.Matches<Event>(revision);
            if (await db.Events.Find(session, e => e.Id == id && e.CurrentStep > 0 && e.FinishedAt == null).AnyAsync() ||
                await db.ProgrammePhotos.Find(session, p => p.EventId == id).AnyAsync() ||
                await db.Interests.Find(session, i => i.EventId == id && i.CheckedInAt != null).AnyAsync())
                return EditResult.Error("Cannot delete a programme with attendance, an active session or photos awaiting review.");
            var ev = await db.Events.FindOneAndDeleteAsync(session, target);
            if (ev is null) return EditResult.Error("Cannot delete a changed programme. Review the latest version.");
            await db.RetireAddressAsync(session, "/events/" + ev.Slug);
            await db.Gallery.UpdateManyAsync(session, g => g.RefType == "event" && g.RefId == ev.Id,
                Builders<GalleryItem>.Update.Unset(g => g.RefId));
            await db.Interests.DeleteManyAsync(session, i => i.EventId == id);
            await cleanup.RetireAsync(session, ev.PosterUrl);
            return EditResult.Notice("Programme deleted.");
        });
        await cleanup.DrainAsync();
        return result;
    }
}
