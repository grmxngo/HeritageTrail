using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Adds, edits and removes the photographs on the public gallery page.</summary>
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

    /// <summary>Loads one photograph for its edit form.</summary>
    public async Task<GalleryItem?> FindAsync(string id) =>
        await db.Gallery.Find(g => g.Id == id).FirstOrDefaultAsync();

    /// <summary>The edit form needs the photograph and the sites and programmes it can be linked to.</summary>
    public async Task<AdminGalleryEdit> FormAsync(GalleryItem item) => new()
    {
        Item = item,
        Sites = await db.Sites.Find(FilterDefinition<HeritageSite>.Empty).SortBy(s => s.Name).ToListAsync(),
        Events = await db.Events.Find(FilterDefinition<Event>.Empty).SortBy(e => e.Title).ToListAsync()
    };

    // Adding and editing use the same caption rule. Null means that the caption is fine.
    private static EditResult? CheckCaption(string? caption) =>
        string.IsNullOrWhiteSpace(caption) ? EditResult.Error("Enter a caption for the image.")
        : caption.Trim().Length > 160 ? EditResult.Error("Caption must be 160 characters or fewer.")
        : null;

    // The form sends the linked entry as "site:id" or "event:id".
    private static (string Kind, string? Id, EditResult? Error) ReadLink(string? refType, string? refTarget)
    {
        if (string.IsNullOrWhiteSpace(refTarget)) return (refType == "event" ? "event" : "site", null, null);
        var parts = refTarget.Split(':', 2);
        return parts.Length == 2 && parts[0] is "site" or "event" && ObjectId.TryParse(parts[1], out _)
            ? (parts[0], parts[1], null)
            : ("site", null, EditResult.Error("Choose an existing site or programme, or leave the link empty."));
    }

    // A photograph without a link is allowed. Otherwise the linked site or programme must still exist.
    private async Task<bool> LinkExistsAsync(string kind, string? id, IClientSessionHandle? session = null)
    {
        if (id is null) return true;
        if (kind == "site")
            return await (session is null ? db.Sites.Find(s => s.Id == id) : db.Sites.Find(session, s => s.Id == id)).AnyAsync();
        return await (session is null ? db.Events.Find(e => e.Id == id) : db.Events.Find(session, e => e.Id == id)).AnyAsync();
    }

    /// <summary>Changes the caption and the link of a photograph. The picture itself stays the same.</summary>
    public async Task<EditResult> UpdateAsync(string id, long? revision, string? caption, string? refType, string? refTarget)
    {
        if (CheckCaption(caption) is { } invalid) return invalid;
        var (kind, refId, error) = ReadLink(refType, refTarget);
        if (error is not null) return error;

        return await db.CatalogueWriteAsync(async session =>
        {
            if (!await LinkExistsAsync(kind, refId, session))
                return EditResult.Error("Choose an existing site or programme, or leave the link empty.");
            var target = Builders<GalleryItem>.Filter.Eq(g => g.Id, id) & EditRevision.Matches<GalleryItem>(revision);
            var saved = await db.Gallery.UpdateOneAsync(session, target, Builders<GalleryItem>.Update
                .Inc(g => g.Revision, 1).Set(g => g.Caption, caption!.Trim())
                .Set(g => g.RefType, kind).Set(g => g.RefId, refId));
            if (saved.MatchedCount == 1) return EditResult.Notice("Image updated.");
            return await db.Gallery.Find(session, g => g.Id == id).AnyAsync() ? EditResult.Conflict : EditResult.Missing;
        });
    }

    /// <summary>Adds a photograph from an uploaded file or from an image already in storage.</summary>
    public async Task<EditResult> AddAsync(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo)
    {
        if (CheckCaption(caption) is { } invalid) return invalid;
        var (kind, refId, linkError) = ReadLink(refType, refTarget);
        if (linkError is not null || !await LinkExistsAsync(kind, refId))
            return EditResult.Error("Choose an existing site or programme, or leave the link empty.");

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
            if (!await LinkExistsAsync(kind, refId, session))
                return EditResult.Error("The selected entry was deleted. Choose another link.");
            if (uploaded) await cleanup.PublishAsync(session, finalUrl);
            else if (!await cleanup.CanAttachAsync(session, finalUrl))
                return EditResult.Error("This upload is no longer available. Choose another file.");
            await db.Gallery.InsertOneAsync(session, new GalleryItem
            {
                Caption = caption!.Trim(), ImageUrl = finalUrl, RefType = kind, RefId = refId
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
