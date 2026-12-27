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
        var events = await db.Events.Find(session, FilterDefinition<Event>.Empty).ToListAsync();
        // The next programme comes first, as on the public page. Finished ones follow, latest first.
        var now = DateTime.UtcNow;
        events = [.. events.Where(e => !e.HasEnded(now)).OrderBy(e => e.StartDate),
            .. events.Where(e => e.HasEnded(now)).OrderByDescending(e => e.StartDate)];
        var interests = await db.Interests.Find(session, FilterDefinition<EventInterest>.Empty)
            .Project(i => new { i.EventId, i.CheckedInAt }).ToListAsync();
        var coordinators = await db.Users.Find(session, u => u.Role == DomainContracts.CoordinatorRole)
            .Project(u => new { u.Id, u.Name }).ToListAsync();
        return new AdminEvents
        {
            Coordinators = coordinators.ToDictionary(u => u.Id, u => u.Name),
            Events = events, InterestCounts = interests.CountBy(i => i.EventId).ToDictionary(),
            Locked = [.. events.Where(e => e.Finished || e.Cancelled).Select(e => e.Id),
                .. interests.Where(i => i.CheckedInAt.HasValue).Select(i => i.EventId)]
        };
    });

    /// <summary>Finds one programme, or null when it has been deleted.</summary>
    public async Task<Event?> FindAsync(string id) =>
        await db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();

    /// <summary>Collects what the form needs besides the programme: the sites and the time zones to choose from.</summary>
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

    /// <summary>Loads the members who registered interest in one programme.</summary>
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

    /// <summary>Programmes are planned a few years ahead and the archive starts in 2000. Other years are typing mistakes.</summary>
    private const int EarliestYear = 2000, YearsAhead = 5;

    /// <summary>No programme lasts longer than a year.</summary>
    private static readonly TimeSpan LongestProgramme = TimeSpan.FromDays(366);

    /// <summary>
    /// Finds every problem that can be seen in the form itself, so the editor can correct them in one go.
    /// SaveAsync runs the same checks before it writes anything.
    /// </summary>
    public async Task<List<EditResult>> CheckAsync(EventInput input)
    {
        var problems = new List<EditResult>();
        var id = InputRules.CleanOptional(input.Id);

        if (!EventTypes.IsValid(input.Type))
            problems.Add(EditResult.Invalid(nameof(input.Type), "Choose one of the four programme types."));
        if (!VenueTimeZones.TryResolve(input.TimeZone, out _))
            problems.Add(EditResult.Invalid(nameof(input.TimeZone), "Choose the time zone of the venue."));

        var startOk = EventInput.TryParseLocal(input.StartDate, out var start);
        var endOk = EventInput.TryParseLocal(input.EndDate, out var end);
        var lastYear = DateTime.UtcNow.Year + YearsAhead;
        if (!startOk)
            problems.Add(EditResult.Invalid(nameof(input.StartDate), "Enter a valid start date and time."));
        else if (start.Year < EarliestYear || start.Year > lastYear)
            problems.Add(EditResult.Invalid(nameof(input.StartDate), $"Check the year of the start date. It must be between {EarliestYear} and {lastYear}."));
        if (!endOk)
            problems.Add(EditResult.Invalid(nameof(input.EndDate), "Enter a valid end date and time."));
        else if (startOk && end <= start)
            problems.Add(EditResult.Invalid(nameof(input.EndDate), "The end date must be after the start date."));
        else if (startOk && end - start > LongestProgramme)
            problems.Add(EditResult.Invalid(nameof(input.EndDate), "A programme can last at most one year. Check the end date."));

        var address = string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug;
        if (!string.IsNullOrWhiteSpace(address))
        {
            var slug = Slug.Create(address);
            if (await db.Events.Find(e => e.Slug == slug && e.Id != id).AnyAsync()) problems.Add(DuplicateSlug);
        }

        var siteId = InputRules.CleanOptional(input.SiteId);
        if (siteId is not null && (!ObjectId.TryParse(siteId, out _) || !await db.Sites.Find(s => s.Id == siteId).AnyAsync()))
            problems.Add(EditResult.Invalid(nameof(input.SiteId), "Choose a site from the list."));

        if (string.IsNullOrWhiteSpace(input.Description))
            problems.Add(EditResult.Invalid(nameof(input.Description), "Describe the programme before publishing."));
        if (string.IsNullOrWhiteSpace(input.Venue))
            problems.Add(EditResult.Invalid(nameof(input.Venue), "Provide the venue or meeting point."));
        if (EventInput.ParseItinerary(input.ItineraryText).Count == 0)
            problems.Add(EditResult.Invalid(nameof(input.ItineraryText), "Add at least one itinerary step."));
        return problems;
    }

    /// <summary>Checks the form, then creates or updates the programme.</summary>
    public async Task<EditResult> SaveAsync(EventInput input)
    {
        var id = InputRules.CleanOptional(input.Id);
        if (id is not null && !ObjectId.TryParse(id, out _)) return EditResult.Missing;
        if ((await CheckAsync(input)).FirstOrDefault() is { } problem) return problem;

        if (!VenueTimeZones.TryResolve(input.TimeZone, out var zone))
            return EditResult.Invalid(nameof(input.TimeZone), "Choose the time zone of the venue.");
        EventInput.TryParseLocal(input.StartDate, out var startLocal);
        EventInput.TryParseLocal(input.EndDate, out var endLocal);
        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug);
        if (id is null && string.IsNullOrWhiteSpace(input.Slug)) slug = await db.FreeAddressAsync("events", slug);
        string? siteId = string.IsNullOrWhiteSpace(input.SiteId) ? null : input.SiteId;

        var saved = id is null ? null : await FindAsync(id);
        if (id is not null)
        {
            if (saved is null) return EditResult.Missing;
            if (input.Slug != saved.Slug)
                return EditResult.Invalid(nameof(input.Slug), "The published address is permanent. Edit the display title instead.");
            if (saved.Revision != input.Revision) return EditResult.Conflict;
            if (saved.Cancelled) return EditResult.Error("The programme has been cancelled and can no longer be edited.");
            if (saved.Finished || await db.Interests.Find(i => i.EventId == id && i.CheckedInAt != null).AnyAsync())
                return EditResult.Error("The programme can no longer be edited, because people have been checked in or it is finished.");
        }
        var itinerary = EventInput.ParseItinerary(input.ItineraryText);
        // Browsers send line breaks as CRLF. Stored that way, an unchanged programme would count as edited.
        var description = input.Description?.Trim().ReplaceLineEndings("\n") ?? "";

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
                return EditResult.Invalid(nameof(input.ItineraryText), $"Itinerary step \"{match.Value}\": use a 24-hour time in order, between {earliest:HH:mm} and {endLocal:HH:mm}.");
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
            .Set(e => e.Description, description)
            .Set(e => e.SiteId, siteId)
            .Set(e => e.Capacity, input.Capacity)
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
            saved.Description != description || saved.SiteId != siteId ||
            saved.StartDate != startUtc || saved.MeetingDate != meetingUtc || saved.EndDate != endUtc ||
            saved.TimeZone != VenueTimeZones.Normalize(input.TimeZone) || saved.Venue != input.Venue?.Trim() ||
            !saved.Itinerary.SequenceEqual(itinerary) || saved.GuideName != InputRules.CleanOptional(input.GuideName))
            update = update.Inc(item => item.AttendanceVersion, 1);

        // Members who registered for another day or place read what it was in their account.
        var was = new List<string>();
        if (saved is not null && (saved.StartDate != startUtc || saved.RegistrationClosesAt != (meetingUtc ?? startUtc)))
            was.Add(ScheduleChange.OldTime(saved));
        if (saved is not null && saved.Venue != input.Venue?.Trim()) was.Add(ScheduleChange.OldPlace(saved));
        if (was.Count > 0)
        {
            var at = DateTime.UtcNow;
            update = update.Set(e => e.Change, new ScheduleChange(at, string.Join(' ', was)))
                .Set(e => e.Changes, [.. saved!.AllChanges, .. was.Select(text => new ScheduleChange(at, text))]);
        }

        // Keep the current poster unless the editor explicitly removes it or uploads a replacement.
        var changePoster = id is null || input.RemovePoster || uploadedPoster is not null;
        if (changePoster) update = update.Set(e => e.PosterUrl, poster);

        EditResult result;
        try
        {
            result = await db.CatalogueWriteAsync(async session =>
            {
                if (input.Capacity < 1 || (id != null && await db.Interests.CountDocumentsAsync(session, i => i.EventId == id) > input.Capacity))
                    return EditResult.Invalid(nameof(input.Capacity), "Provide at least one place and enough for all registered members.");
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

    /// <summary>Deletes a programme that nobody registered for. One with registrations is cancelled instead, so nobody loses it without a word.</summary>
    public async Task<EditResult> DeleteAsync(string id, long? version)
    {
        var result = await db.CatalogueWriteAsync(async session =>
        {
            if (await db.Events.Find(session, e => e.Id == id && e.FinishedAt != null).AnyAsync())
                return EditResult.Error("Cannot delete a programme that is finished.");
            if (await db.Interests.Find(session, i => i.EventId == id).AnyAsync())
                return EditResult.Error("Cannot delete a programme that members registered for. Cancel it instead, so they can read why.");
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null || ev.Version != version) return EditResult.Error("Cannot delete a changed programme. Review the latest version.");
            await db.Events.DeleteOneAsync(session, e => e.Id == id);
            await db.RetireAddressAsync(session, "/events/" + ev.Slug);
            await db.Gallery.UpdateManyAsync(session, g => g.RefType == "event" && g.RefId == ev.Id,
                Builders<GalleryItem>.Update.Unset(g => g.RefId));
            await cleanup.RetireAsync(session, ev.PosterUrl);
            return EditResult.Notice("Programme deleted.");
        });
        await cleanup.DrainAsync();
        return result;
    }
}
