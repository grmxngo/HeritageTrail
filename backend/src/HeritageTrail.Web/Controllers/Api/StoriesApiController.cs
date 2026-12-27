using HeritageTrail.Web.Application.Abstractions;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Api;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoriesApiController(IHeritageTrailDb db) : ControllerBase
{
    [HttpGet("api/v1/stories")]
    [HttpGet("api/v1/stories/{id}")]
    public async Task<IActionResult> Read(string? id = null, [FromQuery] string? site = null,
        [FromQuery(Name = "event")] string? eventSlug = null) =>
        await db.SnapshotAsync<IActionResult>(async session =>
        {
            var rows = await db.Stories.Find(session, s => s.PublishedAt != null && (id == null || s.Id == id))
                .SortByDescending(s => s.PublishedAt).ToListAsync();
            var eventIds = rows.Select(s => s.EventId).OfType<string>().ToArray();
            var events = (await db.Events.Find(session, e => eventIds.Contains(e.Id) && e.FinishedAt != null && e.CancelledAt == null)
                .ToListAsync()).ToDictionary(e => e.Id);
            var siteIds = rows.Select(s => s.SiteId).Concat(events.Values.Select(e => e.SiteId)).OfType<string>().ToArray();
            var sites = (await db.Sites.Find(session, s => siteIds.Contains(s.Id)).ToListAsync()).ToDictionary(s => s.Id);
            var items = new List<object>();
            foreach (var row in rows)
            {
                var ev = events.GetValueOrDefault(row.EventId ?? "");
                if (row.EventId != null && ev == null) continue;
                var place = sites.GetValueOrDefault(row.SiteId ?? ev?.SiteId ?? "");
                if (eventSlug != null && ev?.Slug != eventSlug) continue;
                if (site != null && place?.Slug != site) continue;
                items.Add(new { row.Id, row.Author, row.Title, row.Intro, row.PublishedAt,
                    body = id == null ? null : row.Body, siteSlug = place?.Slug, siteName = place?.Name,
                    eventSlug = ev?.Slug, eventTitle = ev?.Title, cover = place?.CoverImage });
            }
            if (id == null) return Ok(items);
            return items.Count == 0 ? NotFound() : Ok(items[0]);
        });
}
