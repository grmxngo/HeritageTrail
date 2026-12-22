using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminAboutController(AdminAboutService service) : AdminControllerBase("About")
{
    [HttpGet("/admin/about")]
    public async Task<IActionResult> About() =>
        View(await service.ListAsync());

    [HttpGet("/admin/about/{slug}")]
    public async Task<IActionResult> AboutEdit(string slug)
    {
        var page = await service.FindAsync(slug);
        return page is null ? NotFound() : View(new AdminAboutEdit { Page = page });
    }

    [HttpPost("/admin/about/{slug}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AboutSave(
        string slug, [FromForm] long? revision,
        [FromForm(Name = "Page.Title")] string? title,
        [FromForm(Name = "Page.Content")] string? content)
    {
        var page = await service.FindAsync(slug);
        if (page is null) return NotFound();
        page.Title = title ?? "";
        page.Content = content ?? "";
        // A validation retry must keep the original revision, even when another tab has since saved.
        page.Revision = revision ?? -1;
        var result = await service.SaveAsync(page, revision);
        if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
        if (result.Outcome == Outcome.Missing) return NotFound();
        if (result.Outcome == Outcome.Success) return Finish(result, nameof(About));

        ModelState.AddModelError(string.Empty, result.Message);
        return View("AboutEdit", new AdminAboutEdit { Page = page });
    }
}
