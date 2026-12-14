using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "Our Programmes": the programmes conducted for heritage awareness, cultural activities, exhibitions
/// and heritage walks. The admin creates, edits and deletes them, and sees which members registered interest.
/// </summary>
/// <remarks>
/// Dates deserve one note. The admin types the clock time of the venue ("19:30" in Rome); the controller
/// converts it to the UTC instant it stands for and stores that together with the zone. The public site converts
/// it back, so every visitor sees the venue's local time.
/// </remarks>
public sealed class AdminEventsController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;
    private readonly ImageUploadService _uploads;

    public AdminEventsController(IHeritageTrailDb db, ImageUploadService uploads) : base("Events")
    {
        _db = db;
        _uploads = uploads;
    }

    /// <summary>GET /admin/events — every programme, newest start first, with the number of interested members.</summary>
    [HttpGet("/admin/events")]
    public async Task<IActionResult> Events()
    {
        var events = await _db.Events.Find(FilterDefinition<Event>.Empty).SortByDescending(e => e.StartDate).ToListAsync();

        // Count the interests per programme in memory: one query for all records instead of one per programme.
        var interests = await _db.Interests.Find(FilterDefinition<EventInterest>.Empty).ToListAsync();
        return View(new AdminEvents
        {
            Events = events,
            InterestCounts = interests.GroupBy(i => i.EventId).ToDictionary(g => g.Key, g => g.Count()),
        });
    }

    /// <summary>GET /admin/events/new — an empty form (UTC preselected as the venue's zone).</summary>
    [HttpGet("/admin/events/new")]
    public async Task<IActionResult> EventNew() =>
        View("EventEdit", await EventFormModelAsync(new EventInput { TimeZone = "UTC" }));

    /// <summary>GET /admin/events/{id}/edit — loads the edit form for a programme.</summary>
    [HttpGet("/admin/events/{id}/edit")]
    public async Task<IActionResult> EventEdit(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var ev = await _db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();
        if (ev is null) return NotFound();
        return View("EventEdit", await EventFormModelAsync(EventInput.FromEvent(ev)));
    }

    /// <summary>POST /admin/events — creates or updates a programme.</summary>
    [HttpPost("/admin/events")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EventSave(EventInput input)
    {
        if (!ModelState.IsValid) return View("EventEdit", await EventFormModelAsync(input));

        var id = string.IsNullOrWhiteSpace(input.Id) ? null : input.Id.Trim();
        if (id is not null && !IsValidId(id)) return NotFound();

        if (!ProgrammeTypes.IsValid(input.Type))
        {
            ModelState.AddModelError(nameof(input.Type), "Choose one of the four programme types.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        if (!VenueTimeZones.TryResolve(input.TimeZone, out var zone))
        {
            ModelState.AddModelError(nameof(input.TimeZone), "Choose the time zone of the venue.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        if (!EventInput.TryParseLocal(input.StartDate, out var startLocal))
        {
            ModelState.AddModelError(nameof(input.StartDate), "Enter a valid start date and time.");
            return View("EventEdit", await EventFormModelAsync(input));
        }
        if (!EventInput.TryParseLocal(input.EndDate, out var endLocal))
        {
            ModelState.AddModelError(nameof(input.EndDate), "Enter a valid end date and time.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        if (endLocal <= startLocal)
        {
            ModelState.AddModelError(nameof(input.EndDate), "The end date must be after the start date.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug);
        if (await _db.Events.Find(e => e.Slug == slug && e.Id != id).AnyAsync())
        {
            ModelState.AddModelError(nameof(input.Title), "A programme with this title or address already exists. Choose another.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        string? siteId = string.IsNullOrWhiteSpace(input.SiteId) ? null : input.SiteId;
        if (siteId is not null && (!IsValidId(siteId) || !await _db.Sites.Find(s => s.Id == siteId).AnyAsync()))
        {
            ModelState.AddModelError(nameof(input.SiteId), "Choose a site from the list.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        string? poster = input.RemovePoster ? null : InputRules.CleanOptional(input.PosterUrl);
        string? uploadedPoster = null;
        if (input.Poster is { Length: > 0 } file)
        {
            var (url, error) = await _uploads.SaveAsync(file);
            if (url is null)
            {
                ModelState.AddModelError(nameof(input.Poster), $"{file.FileName}: {error}");
                return View("EventEdit", await EventFormModelAsync(input));
            }
            poster = url;
            uploadedPoster = url;
        }
        else if (poster is not null && !InputRules.IsSafeMediaUrl(poster))
        {
            ModelState.AddModelError(nameof(input.PosterUrl), "Enter a valid image address (for example /images/events/petra-by-night.jpg).");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        DateTime startUtc, endUtc;
        try
        {
            startUtc = VenueTimeZones.ToUtc(startLocal, zone);
            endUtc = VenueTimeZones.ToUtc(endLocal, zone);
        }
        catch (ArgumentException)
        {
            await _uploads.DeleteAsync(uploadedPoster);
            ModelState.AddModelError(nameof(input.StartDate), "That time does not exist on this date in the venue's time zone (clocks change that night).");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        try
        {
            if (id is null)
            {
                await _db.Events.InsertOneAsync(new Event
                {
                    Title = input.Title.Trim(),
                    Slug = slug,
                    Type = input.Type,
                    Description = input.Description?.Trim() ?? "",
                    SiteId = siteId,
                    StartDate = startUtc,
                    EndDate = endUtc,
                    TimeZone = VenueTimeZones.Normalize(input.TimeZone),
                    Venue = input.Venue?.Trim() ?? "",
                    Itinerary = EventInput.ParseItinerary(input.ItineraryText),
                    GuideName = InputRules.CleanOptional(input.GuideName),
                    PosterUrl = poster
                });
            }
            else
            {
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
                var result = await _db.Events.UpdateOneAsync(e => e.Id == id, update);
                if (result.MatchedCount == 0)
                {
                    await _uploads.DeleteAsync(uploadedPoster);
                    return NotFound();
                }
            }
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            await _uploads.DeleteAsync(uploadedPoster);
            ModelState.AddModelError(nameof(input.Title), "A programme with this title or address already exists. Choose another.");
            return View("EventEdit", await EventFormModelAsync(input));
        }

        if (input.PosterUrl != poster)
        {
            await _uploads.DeleteIfUnusedAsync(_db, input.PosterUrl);
        }

        TempData["Notice"] = string.IsNullOrEmpty(id) ? "Programme created." : "Programme updated.";
        return RedirectToAction(nameof(Events));
    }

    /// <summary>POST /admin/events/{id}/delete — removes a programme and its interest records.</summary>
    [HttpPost("/admin/events/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EventDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Events));
        var ev = await _db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();
        if (ev is not null)
        {
            await _db.Gallery.UpdateManyAsync(g => g.RefType == "event" && g.RefId == ev.Id,
                Builders<GalleryItem>.Update.Unset(g => g.RefId));
            await _db.Events.DeleteOneAsync(e => e.Id == ev.Id);
            await _db.Interests.DeleteManyAsync(i => i.EventId == id);
            await _uploads.DeleteIfUnusedAsync(_db, ev.PosterUrl);
            TempData["Notice"] = "Programme deleted.";
        }
        return RedirectToAction(nameof(Events));
    }

    /// <summary>GET /admin/events/{id}/interested — members registered for a programme.</summary>
    [HttpGet("/admin/events/{id}/interested")]
    public async Task<IActionResult> Interested(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var ev = await _db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();
        if (ev is null) return NotFound();

        // Interests keep the sign-up order; the members are looked up by their ids in one query.
        var interests = await _db.Interests.Find(i => i.EventId == id).SortBy(i => i.CreatedAt).ToListAsync();
        var userIds = interests.Select(i => i.UserId).ToList();
        var users = userIds.Count == 0
            ? new List<User>()
            : await _db.Users.Find(u => userIds.Contains(u.Id)).ToListAsync();
        return View(new AdminInterested { Ev = ev, Interests = interests, Users = users });
    }

    /// <summary>Assembles the data the programme form needs: the form values plus the list of sites.</summary>
    private async Task<AdminEventEdit> EventFormModelAsync(EventInput input)
    {
        var sites = await _db.Sites.Find(FilterDefinition<HeritageSite>.Empty).ToListAsync();
        return new AdminEventEdit
        {
            Input = input,
            Sites = sites,
            CurrentPoster = input.PosterUrl,
            IsNew = string.IsNullOrWhiteSpace(input.Id)
        };
    }
}
