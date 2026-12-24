using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>Admin page for gallery photographs.</summary>
public sealed class AdminGalleryController(AdminGalleryService service) : AdminControllerBase("Gallery")
{
    /// <summary>Shows the photographs and the form for adding one.</summary>
    [HttpGet("/admin/gallery")]
    public async Task<IActionResult> Gallery()
    {
        var page = await service.ListAsync();
        // TempData survives the redirect after a refused upload, so the caption need not be typed again.
        page.Draft = Draft(TempData["Caption"] as string, TempData["ImageUrl"] as string,
            TempData["RefType"] as string, TempData["RefTarget"] as string);
        return View(page);
    }

    // Rebuilds the form values. The link arrives as "site:id" or "event:id".
    private static GalleryItem Draft(string? caption, string? imageUrl, string? refType, string? refTarget)
    {
        var parts = refTarget?.Split(':', 2);
        return new GalleryItem
        {
            Caption = caption ?? "", ImageUrl = imageUrl ?? "",
            RefType = parts?.Length == 2 ? parts[0] : refType == "event" ? "event" : "site",
            RefId = parts?.Length == 2 ? parts[1] : null
        };
    }

    /// <summary>Adds a photograph.</summary>
    [HttpPost("/admin/gallery")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryAdd(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo)
    {
        var result = await service.AddAsync(caption, imageUrl, refType, refTarget, photo);
        if (result.Outcome != Outcome.Success)
        {
            // TempData is a cookie, so only values that the form itself could hold are kept.
            if (caption?.Length <= 160) TempData["Caption"] = caption;
            if (imageUrl?.Length <= 500) TempData["ImageUrl"] = imageUrl;
            if (refType?.Length <= 10) TempData["RefType"] = refType;
            if (refTarget?.Length <= 40) TempData["RefTarget"] = refTarget;
        }
        return Finish(result, nameof(Gallery));
    }

    /// <summary>Shows the form for the caption and the link of one photograph.</summary>
    [HttpGet("/admin/gallery/{id}/edit")]
    public async Task<IActionResult> GalleryEdit(string id)
    {
        var item = IsValidId(id) ? await service.FindAsync(id) : null;
        return item is null ? NotFound() : View(await service.FormAsync(item));
    }

    /// <summary>Saves the caption and the link of one photograph.</summary>
    [HttpPost("/admin/gallery/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GallerySave(string id, [FromForm] long? revision, string? caption, string? refType, string? refTarget)
    {
        var item = IsValidId(id) ? await service.FindAsync(id) : null;
        if (item is null) return NotFound();
        var result = await service.UpdateAsync(id, revision, caption, refType, refTarget);
        if (result.Outcome == Outcome.Missing) return NotFound();
        if (result.Outcome == Outcome.Success) return Finish(result, nameof(Gallery));

        if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
        ModelState.AddModelError(string.Empty, result.Message);
        // Show what the administrator typed. A retry keeps the revision of the original form.
        var draft = Draft(caption, item.ImageUrl, refType, refTarget);
        (item.Caption, item.RefType, item.RefId) = (draft.Caption, draft.RefType, draft.RefId);
        item.Revision = revision ?? -1;
        return View(nameof(GalleryEdit), await service.FormAsync(item));
    }

    /// <summary>Removes a photograph.</summary>
    [HttpPost("/admin/gallery/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Gallery));
        return Finish(await service.DeleteAsync(id), nameof(Gallery));
    }
}
