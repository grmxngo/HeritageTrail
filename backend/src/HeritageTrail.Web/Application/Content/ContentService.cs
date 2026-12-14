using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

/// <summary>
/// Read-only content the public site needs around the pages: About us pages, categories and the gallery.
/// All of it is written by the admin console; visitors only ever read it here.
/// </summary>
public sealed class ContentService : ApplicationService
{
    private readonly IHeritageTrailDb _db;

    public ContentService(IHeritageTrailDb db)
    {
        _db = db;
    }

    /// <summary>The six "About us" pages.</summary>
    public async Task<OperationResult> AboutPages() =>
        Ok(await _db.AboutPages.Find(FilterDefinition<AboutPage>.Empty).ToListAsync());

    /// <summary>One "About us" page by its slug.</summary>
    public async Task<OperationResult> AboutPage(string slug)
    {
        var page = await _db.AboutPages.Find(p => p.Slug == slug).FirstOrDefaultAsync();
        if (page is null) return NotFound(new { error = $"About page '{slug}' not found" });
        return Ok(page);
    }

    /// <summary>All categories, for the filter chips on the Heritage Sites page.</summary>
    public async Task<OperationResult> Categories() =>
        Ok(await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync());

    /// <summary>Every image in the gallery, enriched with resolved site or programme links when available.</summary>
    public async Task<OperationResult> Gallery()
    {
        var items = await _db.Gallery.Find(FilterDefinition<GalleryItem>.Empty).ToListAsync();
        var sites = await _db.Sites.Find(FilterDefinition<HeritageSite>.Empty).ToListAsync();
        var events = await _db.Events.Find(FilterDefinition<Event>.Empty).ToListAsync();

        var siteById = sites.ToDictionary(s => s.Id);
        var siteBySlug = sites.ToDictionary(s => s.Slug, StringComparer.OrdinalIgnoreCase);
        var eventById = events.ToDictionary(e => e.Id);

        var enriched = items.Select(item =>
        {
            string? refUrl = null;
            string? refTitle = null;

            if (!string.IsNullOrEmpty(item.RefId))
            {
                if (item.RefType == "event" && eventById.TryGetValue(item.RefId, out var ev))
                {
                    refUrl = $"/events/{ev.Slug}";
                    refTitle = ev.Title;
                }
                else if (item.RefType == "site" && siteById.TryGetValue(item.RefId, out var site))
                {
                    refUrl = $"/sites/{site.Slug}";
                    refTitle = site.Name;
                }
            }
            else if (item.RefType == "site" && item.ImageUrl.StartsWith("/images/sites/", StringComparison.OrdinalIgnoreCase))
            {
                // Resolve media-library site photographs ("/images/sites/{slug}/...") to their site guide automatically.
                var rest = item.ImageUrl["/images/sites/".Length..];
                var slash = rest.IndexOf('/');
                if (slash > 0 && siteBySlug.TryGetValue(rest[..slash], out var site))
                {
                    refUrl = $"/sites/{site.Slug}";
                    refTitle = site.Name;
                }
            }

            return new
            {
                item.Id,
                item.ImageUrl,
                item.Caption,
                item.RefType,
                item.RefId,
                refUrl,
                refTitle
            };
        }).ToList();

        return Ok(enriched);
    }
}
