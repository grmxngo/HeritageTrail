using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "Adding Gallery section: images of different heritage sites and programmes conducted must be added
/// by the admin". Images come either from the media library (a path such as /images/sites/petra/img2.jpg) or
/// from the admin's own files through the upload control.
/// </summary>
public sealed class AdminGalleryController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;
    private readonly ImageUploadService _uploads;

    public AdminGalleryController(IHeritageTrailDb db, ImageUploadService uploads) : base("Gallery")
    {
        _db = db;
        _uploads = uploads;
    }

    /// <summary>GET /admin/gallery — the gallery as a grid of thumbnails with captions.</summary>
    [HttpGet("/admin/gallery")]
    public async Task<IActionResult> Gallery()
    {
        var items = await _db.Gallery.Find(FilterDefinition<GalleryItem>.Empty).ToListAsync();
        var sites = await _db.Sites.Find(FilterDefinition<HeritageSite>.Empty).SortBy(s => s.Name).ToListAsync();
        var events = await _db.Events.Find(FilterDefinition<Event>.Empty).SortBy(e => e.Title).ToListAsync();
        return View(new AdminGallery { Items = items, Sites = sites, Events = events });
    }

    /// <summary>POST /admin/gallery — adds one image (an uploaded file, or a library address typed by the admin).</summary>
    [HttpPost("/admin/gallery")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryAdd(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(caption))
        {
            TempData["Error"] = "Enter a caption for the image.";
            return RedirectToAction(nameof(Gallery));
        }
        if (caption.Trim().Length > 160)
        {
            TempData["Error"] = "Caption must be 160 characters or fewer.";
            return RedirectToAction(nameof(Gallery));
        }

        var kind = refType == "event" ? "event" : "site";
        string? refId = null;
        if (!string.IsNullOrWhiteSpace(refTarget))
        {
            var parts = refTarget.Split(':', 2);
            if (parts.Length == 2 && IsValidId(parts[1]))
            {
                kind = parts[0];
                var id = parts[1];
                refId = kind switch
                {
                    "site" => await _db.Sites.Find(s => s.Id == id).Project(s => s.Id).FirstOrDefaultAsync(),
                    "event" => await _db.Events.Find(e => e.Id == id).Project(e => e.Id).FirstOrDefaultAsync(),
                    _ => null
                };
            }
            if (refId is null)
            {
                TempData["Error"] = "Choose an existing site or programme, or leave the link empty.";
                return RedirectToAction(nameof(Gallery));
            }
        }

        string? finalUrl = null;
        if (photo is { Length: > 0 })
        {
            var (url, error) = await _uploads.SaveAsync(photo);
            if (url is null)
            {
                // The reason comes from the upload rules (wrong type, too large, not an image …).
                TempData["Error"] = $"{photo.FileName}: {error}";
                return RedirectToAction(nameof(Gallery));
            }
            finalUrl = url;
        }
        else if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            finalUrl = imageUrl.Trim();
            // Only media of this site or a web address is accepted; this keeps "javascript:" and similar out.
            if (finalUrl.Length > 500 || !InputRules.IsSafeMediaUrl(finalUrl))
            {
                TempData["Error"] = "Enter a valid image address (for example /images/sites/petra/img0.jpg).";
                return RedirectToAction(nameof(Gallery));
            }
        }

        if (finalUrl is null)
        {
            TempData["Error"] = "Choose an image to upload, or enter an image address.";
            return RedirectToAction(nameof(Gallery));
        }

        await _db.Gallery.InsertOneAsync(new GalleryItem
        {
            Caption = caption.Trim(),
            ImageUrl = finalUrl,
            RefType = kind,
            RefId = refId
        });
        TempData["Notice"] = "Image added.";
        return RedirectToAction(nameof(Gallery));
    }

    /// <summary>POST /admin/gallery/{id}/delete — removes one gallery image and, when it was uploaded, its file.</summary>
    [HttpPost("/admin/gallery/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Gallery));
        var item = await _db.Gallery.Find(g => g.Id == id).FirstOrDefaultAsync();
        if (item is not null)
        {
            await _db.Gallery.DeleteOneAsync(g => g.Id == id);
            await _uploads.DeleteIfUnusedAsync(_db, item.ImageUrl);
            TempData["Notice"] = "Image removed.";
        }
        return RedirectToAction(nameof(Gallery));
    }
}
