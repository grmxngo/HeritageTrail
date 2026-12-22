using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

/// <summary>Reads the site directory, individual guides and their events.</summary>
public sealed class SitesService(IHeritageTrailDb db) : ApplicationService
{
    /// <summary>
    /// Applies country, text, category and association filters before pagination.
    /// </summary>
    /// <param name="category">Only sites of this category name.</param>
    /// <param name="q">A country name or code, or literal text in a place name or location.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1–50.</param>
    /// <param name="associated">True for "Other heritage locations" only, false for main sites only, null for both.</param>
    /// <param name="directory">Include the category filters only for a rendered directory page.</param>
    public async Task<OperationResult> List(string? category, string? q, int page = 1, int pageSize = 20,
        bool? associated = null, bool directory = false)
    {
        // 1. Guard the search text before it is used.
        if (q?.Length > InputRules.SearchLength) return BadRequest(new { error = "Search must be 200 characters or fewer." });

        // 2. Build one MongoDB filter by combining the parts that were supplied. "filter &= …" joins the
        //    conditions with AND; an untouched Empty filter matches every document.
        var filter = Builders<HeritageSite>.Filter.Empty;
        if (!string.IsNullOrWhiteSpace(category))
            filter &= Builders<HeritageSite>.Filter.Eq(s => s.Category, category);
        if (associated is not null)
            filter &= Builders<HeritageSite>.Filter.Eq(s => s.IsAssociated, associated.Value);
        if (q?.Contains('\0') == true) return BadRequest(new { error = "Invalid search character." });
        if (!string.IsNullOrWhiteSpace(q)) filter &= SiteSearch.Filter(q);

        // 3. Clamp the paging numbers, then read the total count and one page of items in alphabetical order.
        var paging = InputRules.Pagination(page, pageSize);
        page = paging.Page;
        pageSize = paging.Size;
        var total = await db.Sites.CountDocumentsAsync(filter);
        var items = await db.Sites.Find(filter)
            .SortBy(s => s.Name).ThenBy(s => s.Id)
            .Skip(paging.Skip)
            .Limit(pageSize)
            .ToListAsync();

        if (!directory) return Ok(new { total, page, pageSize, items });

        var categories = await db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        return Ok(new { total, page, pageSize, items, categories });
    }

    /// <summary>Returns one site by its slug, for the site detail page.</summary>
    public async Task<OperationResult> Get(string slug, bool guide = false)
    {
        var site = await db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });
        if (!guide) return Ok(site);

        // A guide needs the programme list and at most three neighbouring cards.
        // Reuse the resolved ID instead of reading the site again for its events.
        var events = await SiteEvents(site.Id);
        var peers = await db.Sites.Find(s => s.Category == site.Category)
            .SortBy(s => s.Name).ThenBy(s => s.Id).Limit(50)
            .Project(s => new { s.Id, s.Slug, s.Name, s.Category, s.IsAssociated, s.Location, s.Images, s.CoverImage })
            .ToListAsync();
        var start = peers.FindIndex(s => s.Id == site.Id) + 1;
        var related = peers.Skip(start).Concat(peers.Take(start)).Where(s => s.Id != site.Id).Take(3);
        return Ok(new { site, events, related });
    }

    /// <summary>Returns the programmes that take place at one site, soonest first.</summary>
    public async Task<OperationResult> Events(string slug)
    {
        var site = await db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });

        return Ok(await SiteEvents(site.Id));
    }

    private Task<List<Event>> SiteEvents(string id) =>
        db.Events.Find(e => e.SiteId == id).SortBy(e => e.StartDate).ToListAsync();
}
