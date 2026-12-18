using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

public sealed class AdminGalleryService(IHeritageTrailDb db, ImageUploadService uploads)
{
    public async Task<AdminGallery> ListAsync()
    {
        var items = await db.Gallery.Find(FilterDefinition<GalleryItem>.Empty).ToListAsync();
        var sites = await db.Sites.Find(FilterDefinition<HeritageSite>.Empty).SortBy(s => s.Name).ToListAsync();
        var events = await db.Events.Find(FilterDefinition<Event>.Empty).SortBy(e => e.Title).ToListAsync();
        return new AdminGallery { Items = items, Sites = sites, Events = events };
    }

    public async Task<EditResult> AddAsync(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(caption))
            return EditResult.Error("Enter a caption for the image.");
        if (caption.Trim().Length > 160)
            return EditResult.Error("Caption must be 160 characters or fewer.");

        var kind = refType == "event" ? "event" : "site";
        string? refId = null;
        if (!string.IsNullOrWhiteSpace(refTarget))
        {
            var parts = refTarget.Split(':', 2);
            if (parts.Length == 2 && ObjectId.TryParse(parts[1], out _))
            {
                kind = parts[0];
                var id = parts[1];
                refId = kind switch
                {
                    "site" => await db.Sites.Find(s => s.Id == id).Project(s => s.Id).FirstOrDefaultAsync(),
                    "event" => await db.Events.Find(e => e.Id == id).Project(e => e.Id).FirstOrDefaultAsync(),
                    _ => null
                };
            }
            if (refId is null)
                return EditResult.Error("Choose an existing site or programme, or leave the link empty.");
        }

        string? finalUrl = null;
        if (photo is { Length: > 0 })
        {
            var (url, error) = await uploads.SaveAsync(photo);
            if (url is null)
                return EditResult.Error($"{photo.FileName}: {error}");
            finalUrl = url;
        }
        else if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            finalUrl = imageUrl.Trim();
            if (finalUrl.Length > 500 || !InputRules.IsSafeMediaUrl(finalUrl))
                return EditResult.Error("Enter a valid image address (for example /images/sites/petra/img0.jpg).");
        }

        if (finalUrl is null)
            return EditResult.Error("Choose an image to upload, or enter an image address.");

        await db.Gallery.InsertOneAsync(new GalleryItem
        {
            Caption = caption.Trim(),
            ImageUrl = finalUrl,
            RefType = kind,
            RefId = refId
        });
        return EditResult.Notice("Image added.");
    }

    public async Task<EditResult> DeleteAsync(string id)
    {
        var item = await db.Gallery.FindOneAndDeleteAsync(g => g.Id == id);
        if (item is null) return EditResult.Missing;
        await uploads.DeleteIfUnusedAsync(db, item.ImageUrl);
        return EditResult.Notice("Image removed.");
    }
}
