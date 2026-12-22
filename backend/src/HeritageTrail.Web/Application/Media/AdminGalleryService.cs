using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Adds and removes the photographs on the public gallery page.</summary>
public sealed class AdminGalleryService(IHeritageTrailDb db, ImageUploadService uploads, AssetCleanup cleanup, PublicationMedia media)
{
    /// <summary>Loads the photographs, with the sites and programmes a new one can be linked to.</summary>
    public async Task<AdminGallery> ListAsync()
    {
        var items = await db.Gallery.Find(FilterDefinition<GalleryItem>.Empty).ToListAsync();
        var sites = await db.Sites.Find(FilterDefinition<HeritageSite>.Empty).SortBy(s => s.Name).ToListAsync();
        var events = await db.Events.Find(FilterDefinition<Event>.Empty).SortBy(e => e.Title).ToListAsync();
        return new AdminGallery { Items = items, Sites = sites, Events = events };
    }

    /// <summary>Adds a photograph from an uploaded file or from an image already in storage.</summary>
    public async Task<EditResult> AddAsync(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(caption))
            return EditResult.Error("Enter a caption for the image.");
        if (caption.Trim().Length > 160)
            return EditResult.Error("Caption must be 160 characters or fewer.");

        var kind = refType == "event" ? "event" : "site";
        string? refId = null;
        // The form sends the linked entry as "site:id" or "event:id". Check that it exists.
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

        // An uploaded file is preferred over a typed address.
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
            if (finalUrl.Length > 500 || !await media.AvailableAsync(finalUrl))
                return EditResult.Error("Choose a verified original photograph. The file or its preview is unavailable.");
        }

        if (finalUrl is null)
            return EditResult.Error("Choose an image to upload, or enter an image address.");

        var uploaded = photo is { Length: > 0 };
        // Check the link again inside the transaction: another administrator may have just deleted the entry.
        var result = await db.CatalogueWriteAsync(async session =>
        {
            if (refId is not null && !(kind == "site"
                ? await db.Sites.Find(session, s => s.Id == refId).AnyAsync()
                : await db.Events.Find(session, e => e.Id == refId).AnyAsync()))
                return EditResult.Error("The selected entry was deleted. Choose another link.");
            if (uploaded) await cleanup.PublishAsync(session, finalUrl);
            else if (!await cleanup.CanAttachAsync(session, finalUrl))
                return EditResult.Error("This upload is no longer available. Choose another file.");
            await db.Gallery.InsertOneAsync(session, new GalleryItem
            {
                Caption = caption.Trim(), ImageUrl = finalUrl, RefType = kind, RefId = refId
            });
            return EditResult.Notice("Image added.");
        });
        // The record was not saved, so the uploaded file must not be left behind.
        if (uploaded && result.Outcome != Outcome.Success) await cleanup.DiscardAsync(finalUrl);
        return result;
    }

    /// <summary>Removes a photograph, and its file when nothing else uses it.</summary>
    public async Task<EditResult> DeleteAsync(string id)
    {
        var result = await db.CatalogueWriteAsync(async session =>
        {
            var item = await db.Gallery.FindOneAndDeleteAsync(session, g => g.Id == id);
            if (item is null) return EditResult.Missing;
            await cleanup.RetireAsync(session, item.ImageUrl);
            return EditResult.Notice("Image removed.");
        });
        await cleanup.DrainAsync();
        return result;
    }
}
