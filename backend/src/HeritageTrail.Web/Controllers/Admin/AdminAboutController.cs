using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "About us: the link will have various sub links and for each link a page must be designed whose
/// information part can be edited by the admin member." The six pages are created by the seed with exactly the
/// names of the brief; the admin edits the title and the text of each.
/// </summary>
public sealed class AdminAboutController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;

    public AdminAboutController(IHeritageTrailDb db) : base("About")
    {
        _db = db;
    }

    /// <summary>GET /admin/about — the list of the six pages with an Edit link each.</summary>
    [HttpGet("/admin/about")]
    public async Task<IActionResult> About()
    {
        var pages = await _db.AboutPages.Find(FilterDefinition<AboutPage>.Empty).ToListAsync();
        return View(new AdminAboutPages { Pages = pages });
    }

    /// <summary>GET /admin/about/{slug} — the edit form for one page.</summary>
    [HttpGet("/admin/about/{slug}")]
    public async Task<IActionResult> AboutEdit(string slug)
    {
        var page = await _db.AboutPages.Find(p => p.Slug == slug).FirstOrDefaultAsync();
        if (page is null) return NotFound();
        return View(new AdminAboutEdit { Page = page });
    }

    /// <summary>POST /admin/about/{slug} — saves the title and the text of one page.</summary>
    [HttpPost("/admin/about/{slug}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AboutSave(
        string slug,
        [FromForm(Name = "Page.Title")] string? title,
        [FromForm(Name = "Page.Content")] string? content)
    {
        var existing = await _db.AboutPages.Find(p => p.Slug == slug).FirstOrDefaultAsync();
        if (existing is null) return NotFound();

        // 1. Both fields are required and bounded; when invalid, show the form again with what was typed and its hero image preserved.
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content))
        {
            ModelState.AddModelError(string.Empty, "Title and content are both required.");
            return View("AboutEdit", new AdminAboutEdit
            {
                Page = new AboutPage
                {
                    Id = existing.Id,
                    Slug = existing.Slug,
                    HeroImage = existing.HeroImage,
                    Title = title ?? "",
                    Content = content ?? ""
                }
            });
        }
        if (title.Trim().Length > 80 || content.Trim().Length > 20000)
        {
            ModelState.AddModelError(string.Empty, "Title must be 80 characters or fewer and content 20,000 characters or fewer.");
            return View("AboutEdit", new AdminAboutEdit
            {
                Page = new AboutPage
                {
                    Id = existing.Id,
                    Slug = existing.Slug,
                    HeroImage = existing.HeroImage,
                    Title = title ?? "",
                    Content = content ?? ""
                }
            });
        }

        // 2. Update the page that has this fixed slug. The slug itself is never changed here, so the public
        //    address of the page and the "About us" menu stay stable.
        var result = await _db.AboutPages.UpdateOneAsync(
            p => p.Slug == slug,
            Builders<AboutPage>.Update
                .Set(p => p.Title, title.Trim())
                .Set(p => p.Content, content.Trim()));
        if (result.MatchedCount == 0) return NotFound();

        TempData["Notice"] = "About page updated.";
        return RedirectToAction(nameof(About));
    }
}
