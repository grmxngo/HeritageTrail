using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminAboutController(AdminAboutService service) : AdminControllerBase("About")
{
    /// <summary>Lists the About pages.</summary>
    [HttpGet("/admin/about")]
    public async Task<IActionResult> About() =>
        View(await service.ListAsync());

    /// <summary>Opens the form for one page.</summary>
    [HttpGet("/admin/about/{slug}")]
    public async Task<IActionResult> AboutEdit(string slug)
    {
        var page = await service.FindAsync(slug);
        return page is null ? NotFound() : View(new AdminAboutEdit { Page = page });
    }

    /// <summary>Saves the text, the main picture and the pictures inside the text of one page.</summary>
    [HttpPost("/admin/about/{slug}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AboutSave(
        string slug, [FromForm] long? revision,
        [FromForm(Name = "Page.Title")] string? title,
        [FromForm(Name = "Page.Content")] string? content,
        IFormFile? photo, string? imageUrl, bool removeImage = false)
    {
        var page = await service.FindAsync(slug);
        if (page is null) return NotFound();
        page.Title = title ?? "";
        page.Content = content ?? "";
        // A validation retry must keep the original revision, even when another tab has since saved.
        page.Revision = revision ?? -1;
        var result = await service.SaveAsync(page, revision, new AboutPicture(photo, imageUrl, removeImage),
            Request.Form.Files.Where(file => file.Name.StartsWith(AboutText.PictureField))
                .ToDictionary(file => file.Name[AboutText.PictureField.Length..]));
        if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
        if (result.Outcome == Outcome.Missing) return NotFound();
        if (result.Outcome == Outcome.Success) return Finish(result, nameof(About));

        ModelState.AddModelError(string.Empty, result.Message);
        return View("AboutEdit", new AdminAboutEdit { Page = page, ImageUrl = imageUrl, RemoveImage = removeImage });
    }
}
