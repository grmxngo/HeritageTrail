using System.Globalization;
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
/// ADMIN → "Heritage Sites" and ADMIN → "Other Heritage Locations" / "List of Other associated Heritage Sites".
/// Both lists hold <see cref="HeritageSite"/> documents; the only difference is the IsAssociated flag, so they
/// share one form and one save action. The form covers every field of the brief's "Heritage Site Link":
/// site name, location, historical background, architecture and significance — plus the extra content the
/// public page shows (cultural background, story, images, timeline, films, facts, coordinates).
/// </summary>
public sealed class AdminSitesController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;
    private readonly ImageUploadService _uploads;

    public AdminSitesController(IHeritageTrailDb db, ImageUploadService uploads) : base("Sites")
    {
        _db = db;
        _uploads = uploads;
    }

    /// <summary>GET /admin/sites — every main heritage site, by name.</summary>
    [HttpGet("/admin/sites")]
    public async Task<IActionResult> Sites()
    {
        var sites = await _db.Sites.Find(site => !site.IsAssociated).SortBy(site => site.Name).ToListAsync();
        return View(new AdminSites { Sites = sites, ProgrammeCounts = await ProgrammeCountsAsync() });
    }

    /// <summary>GET /admin/locations — the heritage locations associated with the organisation, with their images.</summary>
    [HttpGet("/admin/locations")]
    public async Task<IActionResult> Locations()
    {
        var sites = await _db.Sites.Find(site => site.IsAssociated).SortBy(site => site.Name).ToListAsync();
        return View(new AdminSites { Sites = sites, ProgrammeCounts = await ProgrammeCountsAsync() });
    }

    /// <summary>GET /admin/sites/new — an empty form.</summary>
    [HttpGet("/admin/sites/new")]
    public async Task<IActionResult> SiteNew()
    {
        var categories = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        return View("SiteEdit", new AdminSiteEdit
        {
            Input = new SiteInput { Category = categories.FirstOrDefault()?.Name ?? "" },
            Categories = categories,
            Images = new List<string>(),
            IsNew = true
        });
    }

    /// <summary>GET /admin/locations/new — an empty form with the "associated location" flag already switched on.</summary>
    [HttpGet("/admin/locations/new")]
    public async Task<IActionResult> LocationNew()
    {
        var categories = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        return View("SiteEdit", new AdminSiteEdit
        {
            Input = new SiteInput { Category = categories.FirstOrDefault()?.Name ?? "", IsAssociated = true },
            Categories = categories,
            Images = new List<string>(),
            IsNew = true
        });
    }

    /// <summary>GET /admin/sites/{id}/edit — loads the edit form for a site.</summary>
    [HttpGet("/admin/sites/{id}/edit")]
    public async Task<IActionResult> SiteEdit(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var site = await _db.Sites.Find(s => s.Id == id).FirstOrDefaultAsync();
        if (site is null) return NotFound();

        var categories = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        return View("SiteEdit", new AdminSiteEdit
        {
            Input = SiteInput.FromSite(site),
            Categories = categories,
            Images = site.Images,
            IsNew = false
        });
    }

    /// <summary>POST /admin/sites — creates or updates a site with server-side validation.</summary>
    [HttpPost("/admin/sites")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SiteSave(SiteInput input)
    {
        if (!ModelState.IsValid) return await SiteFormAsync(input);

        var id = string.IsNullOrWhiteSpace(input.Id) ? null : input.Id.Trim();
        if (id is not null && !IsValidId(id)) return NotFound();

        var category = input.Category.Trim();
        if (!await _db.Categories.Find(c => c.Name == category).AnyAsync())
        {
            ModelState.AddModelError(nameof(input.Category), "Choose a category.");
            return await SiteFormAsync(input);
        }

        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (await _db.Sites.Find(s => s.Slug == slug && s.Id != id).AnyAsync())
        {
            ModelState.AddModelError(nameof(input.Name), "A site with this name or address already exists. Choose another name or address.");
            return await SiteFormAsync(input);
        }

        var removed = input.RemoveImages;
        var images = SiteInput.SplitList(input.ImagesCsv).Where(image => !removed.Contains(image)).ToList();
        if (images.Any(image => !InputRules.IsSafeMediaUrl(image)))
        {
            ModelState.AddModelError(nameof(input.ImagesCsv), "One or more image addresses are invalid.");
            return await SiteFormAsync(input, images.Where(InputRules.IsSafeMediaUrl).ToList());
        }

        var savedNow = new List<string>();
        async Task CleanupSavedAsync()
        {
            foreach (var saved in savedNow) await _uploads.DeleteAsync(saved);
        }

        foreach (var photo in input.Photos ?? new List<IFormFile>())
        {
            if (photo is null || photo.Length == 0) continue;
            var (url, error) = await _uploads.SaveAsync(photo);
            if (url is null)
            {
                ModelState.AddModelError(nameof(input.Photos), $"{photo.FileName}: {error}");
                await CleanupSavedAsync();
                return await SiteFormAsync(input, images);
            }
            images.Add(url);
            savedNow.Add(url);
        }

        if (!TryParseCoordinate(input.Lat, 90, out var latitude))
        {
            await CleanupSavedAsync();
            ModelState.AddModelError(nameof(input.Lat), "Latitude must be a number between -90 and 90.");
            return await SiteFormAsync(input, images);
        }
        if (!TryParseCoordinate(input.Lon, 180, out var longitude))
        {
            await CleanupSavedAsync();
            ModelState.AddModelError(nameof(input.Lon), "Longitude must be a number between -180 and 180.");
            return await SiteFormAsync(input, images);
        }

        foreach (var (field, value, label) in new[]
                 {
                     (nameof(input.Video), input.Video, "film"),
                     (nameof(input.ExplainerVideo), input.ExplainerVideo, "explainer film")
                 })
        {
            if (!string.IsNullOrWhiteSpace(value) && !InputRules.IsSafeMediaUrl(value))
            {
                await CleanupSavedAsync();
                ModelState.AddModelError(field, $"Enter a valid {label} address (for example /videos/petra.webm).");
                return await SiteFormAsync(input, images);
            }
        }

        try
        {
            if (id is null)
            {
                await _db.Sites.InsertOneAsync(new HeritageSite
                {
                    Name = input.Name.Trim(),
                    Slug = slug,
                    Category = category,
                    Location = input.Location.Trim(),
                    HistoricalBackground = input.HistoricalBackground.Trim(),
                    ArchitectureSignificance = input.ArchitectureSignificance.Trim(),
                    CulturalBackground = InputRules.CleanOptional(input.CulturalBackground),
                    Story = InputRules.CleanOptional(input.Story),
                    Images = images,
                    Facts = SiteInput.SplitLines(input.FactsText),
                    Video = InputRules.CleanOptional(input.Video),
                    ExplainerVideo = InputRules.CleanOptional(input.ExplainerVideo),
                    IsAssociated = input.IsAssociated,
                    Timeline = SiteInput.ParseTimeline(input.TimelineText),
                    Quote = SiteInput.ParseQuote(input.QuoteText),
                    GuideName = InputRules.CleanOptional(input.GuideName),
                    Lat = latitude,
                    Lon = longitude
                });
            }
            else
            {
                var update = Builders<HeritageSite>.Update
                    .Set(site => site.Name, input.Name.Trim())
                    .Set(site => site.Slug, slug)
                    .Set(site => site.Category, category)
                    .Set(site => site.Location, input.Location.Trim())
                    .Set(site => site.HistoricalBackground, input.HistoricalBackground.Trim())
                    .Set(site => site.ArchitectureSignificance, input.ArchitectureSignificance.Trim())
                    .Set(site => site.CulturalBackground, InputRules.CleanOptional(input.CulturalBackground))
                    .Set(site => site.Story, InputRules.CleanOptional(input.Story))
                    .Set(site => site.Images, images)
                    .Set(site => site.Facts, SiteInput.SplitLines(input.FactsText))
                    .Set(site => site.Video, InputRules.CleanOptional(input.Video))
                    .Set(site => site.ExplainerVideo, InputRules.CleanOptional(input.ExplainerVideo))
                    .Set(site => site.IsAssociated, input.IsAssociated)
                    .Set(site => site.Timeline, SiteInput.ParseTimeline(input.TimelineText))
                    .Set(site => site.Quote, SiteInput.ParseQuote(input.QuoteText))
                    .Set(site => site.GuideName, InputRules.CleanOptional(input.GuideName))
                    .Set(site => site.Lat, latitude)
                    .Set(site => site.Lon, longitude);
                var result = await _db.Sites.UpdateOneAsync(site => site.Id == id, update);
                if (result.MatchedCount == 0)
                {
                    await CleanupSavedAsync();
                    return NotFound();
                }
            }
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            await CleanupSavedAsync();
            ModelState.AddModelError(nameof(input.Name), "A site with this name or address already exists. Choose another name or address.");
            return await SiteFormAsync(input, images);
        }

        foreach (var image in removed)
        {
            await _uploads.DeleteIfUnusedAsync(_db, image);
        }

        TempData["Notice"] = string.IsNullOrEmpty(id)
            ? (input.IsAssociated ? "Location added." : "Site created.")
            : (input.IsAssociated ? "Location updated." : "Site updated.");
        return RedirectToAction(input.IsAssociated ? nameof(Locations) : nameof(Sites));
    }

    /// <summary>POST /admin/sites/{id}/delete — deletes a site and its uploaded images when no programmes depend on it.</summary>
    [HttpPost("/admin/sites/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SiteDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Sites));
        var site = await _db.Sites.Find(s => s.Id == id).FirstOrDefaultAsync();
        if (site is not null)
        {
            // Programmes reference their venue site by id; block deletion while any programme still points here.
            var inUse = await _db.Events.CountDocumentsAsync(e => e.SiteId == id) > 0;
            if (inUse)
            {
                TempData["Error"] = $"Cannot delete \"{site.Name}\" — programmes still take place at this site.";
                return RedirectToAction(site.IsAssociated ? nameof(Locations) : nameof(Sites));
            }

            await _db.Gallery.UpdateManyAsync(g => g.RefType == "site" && g.RefId == site.Id,
                Builders<GalleryItem>.Update.Unset(g => g.RefId));
            await _db.Sites.DeleteOneAsync(s => s.Id == site.Id);
            await _db.Invitations.DeleteManyAsync(i => i.SiteId == id);
            foreach (var image in site.Images)
            {
                await _uploads.DeleteIfUnusedAsync(_db, image);
            }
            TempData["Notice"] = site.IsAssociated ? "Location deleted." : "Site deleted.";
            return RedirectToAction(site.IsAssociated ? nameof(Locations) : nameof(Sites));
        }
        return RedirectToAction(nameof(Sites));
    }

    /// <summary>Counts the programmes per site in one pass, for the number shown in the lists.</summary>
    private async Task<Dictionary<string, int>> ProgrammeCountsAsync()
    {
        var events = await _db.Events.Find(FilterDefinition<Event>.Empty).ToListAsync();
        return events.Where(e => e.SiteId is not null).GroupBy(e => e.SiteId!).ToDictionary(group => group.Key, group => group.Count());
    }

    /// <summary>
    /// Shows the form again after a refused save. The image list is passed separately when the save stopped in
    /// the middle of the upload step, so the thumbnails match what would be saved.
    /// </summary>
    private async Task<IActionResult> SiteFormAsync(SiteInput input, List<string>? images = null)
    {
        var categories = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();

        // Without an explicit list, the images are the attached ones minus the ticked ones.
        images ??= SiteInput.SplitList(input.ImagesCsv)
            .Where(image => !input.RemoveImages.Contains(image))
            .ToList();

        return View("SiteEdit", new AdminSiteEdit
        {
            Input = input,
            Categories = categories,
            Images = images,
            IsNew = string.IsNullOrWhiteSpace(input.Id)
        });
    }

    /// <summary>Reads an optional coordinate; empty text is accepted as "not given".</summary>
    private static bool TryParseCoordinate(string? text, double limit, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return false;
        if (Math.Abs(number) > limit) return false;
        value = number;
        return true;
    }
}
