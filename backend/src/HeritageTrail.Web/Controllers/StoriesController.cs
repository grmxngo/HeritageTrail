using System.Security.Claims;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers;

[Authorize(Roles = DomainContracts.AdminRole + "," + DomainContracts.CoordinatorRole)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoriesController(IHeritageTrailDb db) : Controller
{
    private bool Admin => User.IsInRole(DomainContracts.AdminRole);
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("/admin/stories")]
    [Authorize(Roles = DomainContracts.AdminRole)]
    public async Task<IActionResult> Index() => View(await db.Stories.Find(_ => true)
        .SortByDescending(s => s.Submitted).ThenByDescending(s => s.PublishedAt).ToListAsync());

    [HttpGet("/admin/stories/{id}")]
    [HttpGet("/coordinator/stories/{id}")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!Admin && Request.Path.StartsWithSegments("/admin")) return Forbid();
        var story = await db.Stories.Find(s => s.Id == id).FirstOrDefaultAsync();
        if (story == null && id == "new" && Admin) story = new Story { Id = Guid.NewGuid().ToString("N") };
        if (story == null && MongoDB.Bson.ObjectId.TryParse(id, out _))
        {
            var ev = await db.Events.Find(e => e.Id == id).FirstOrDefaultAsync();
            if (ev == null || !ev.Finished || ev.Cancelled || (!Admin && ev.CoordinatorId != Actor)) return NotFound();
            story = new Story { Id = id, EventId = id, Title = ev.Title };
        }
        if (story == null || (!Admin && (story.EventId == null ||
            !await db.Events.Find(e => e.Id == id && e.CoordinatorId == Actor).AnyAsync()))) return NotFound();
        return await Editor(story);
    }

    private async Task<IActionResult> Editor(Story story, string? error = null)
    {
        if (error != null) ModelState.AddModelError("", error);
        if (story.EventId != null)
            ViewBag.Programme = await db.Events.Find(e => e.Id == story.EventId).FirstOrDefaultAsync();
        else
            ViewBag.Sites = await db.Sites.Find(_ => true).SortBy(s => s.Name).ToListAsync();
        return View("Edit", story);
    }

    [HttpPost("/admin/stories/{id}")]
    [HttpPost("/coordinator/stories/{id}")]
    public async Task<IActionResult> Save(string id, long revision, string? title, string? intro, string? body,
        string? siteId, string? note, string? command)
    {
        if (!Admin && Request.Path.StartsWithSegments("/admin")) return Forbid();
        var story = await db.Stories.Find(s => s.Id == id).FirstOrDefaultAsync();
        bool recap = MongoDB.Bson.ObjectId.TryParse(id, out _);
        if (story == null)
        {
            if (revision != 0 || (!recap && (!Admin || !Guid.TryParseExact(id, "N", out _)))) return NotFound();
            story = new Story { Id = id, OwnerId = Actor, Author = User.Identity?.Name ?? "HeritageTrail",
                EventId = recap ? id : null };
        }
        if (!Admin && (!recap || story.PublishedAt != null || story.Submitted ||
            command is not ("save" or "submit") ||
            !await db.Events.Find(e => e.Id == id && e.CoordinatorId == Actor).AnyAsync())) return Forbid();
        if (!Admin && recap && story.OwnerId != Actor)
        {
            story.OwnerId = Actor;
            story.Author = User.Identity?.Name ?? story.Author;
        }
        if (!ModelState.IsValid || command is not ("save" or "submit" or "return" or "publish" or "unpublish")) return BadRequest();
        if (revision == story.Revision && (command switch
        {
            "return" => !story.Submitted,
            "submit" => Admin,
            "unpublish" => story.PublishedAt == null,
            "save" => story.PublishedAt != null,
            _ => false
        })) return BadRequest();

        if (command != "unpublish")
        {
            story.Title = title?.Trim() ?? "";
            story.Intro = intro?.Trim() ?? "";
            story.Body = body?.Trim() ?? "";
            if (!recap) story.SiteId = string.IsNullOrWhiteSpace(siteId) ? null : siteId.Trim();
        }
        var originalRevision = story.Revision;
        var result = await db.CatalogueWriteAsync<string?>(async session =>
        {
            var current = await db.Stories.Find(session, s => s.Id == id).FirstOrDefaultAsync();
            if ((current?.Revision ?? 0) != revision || originalRevision != revision)
                return "This story changed in another tab. Copy your text and reload before saving.";
            if (recap)
            {
                var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
                if (ev == null || (!Admin && ev.CoordinatorId != Actor)) return "Access denied";
                if (command != "unpublish" && (!ev.Finished || ev.Cancelled)) return "Finish this programme before editing its report.";
            }
            if (command != "unpublish" && story.SiteId != null &&
                (!MongoDB.Bson.ObjectId.TryParse(story.SiteId, out _) || !await db.Sites.Find(session, s => s.Id == story.SiteId).AnyAsync()))
                return "Choose an existing site or remove the link.";
            if (story.Title.Length is < 1 or > 140 || story.Intro.Length > 350 || story.Body.Length > 16000 ||
                (command is "publish" or "submit" && (story.Intro.Length == 0 || story.Body.Length == 0)))
                return "Give the story a title. Include an introduction and text before submitting or publishing.";
            if (command == "return" && (string.IsNullOrWhiteSpace(note) || note.Length > 600))
                return "Describe the changes needed in up to 600 characters.";
            story.Note = command == "return" ? note!.Trim() : command == "save" ? story.Note : null;
            story.Submitted = command == "submit" || (command == "save" && story.Submitted);
            story.PublishedAt = command == "publish" ? story.PublishedAt ?? DateTime.UtcNow : null;
            story.Revision = revision + 1;
            await db.Stories.ReplaceOneAsync(session, s => s.Id == id, story, new ReplaceOptions { IsUpsert = true });
            return null;
        });
        if (result == "Access denied") return NotFound();
        if (result != null)
        {
            if (result.StartsWith("This story")) Response.StatusCode = 409;
            story.Revision = revision;
            ViewData["note"] = note;
            return await Editor(story, result);
        }
        TempData["StorySaved"] = "Story saved. " + story.Status + ".";
        return Redirect((Admin ? "/admin/stories/" : "/coordinator/stories/") + id);
    }
}
