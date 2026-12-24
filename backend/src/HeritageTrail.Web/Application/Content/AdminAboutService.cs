using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

/// <summary>The picture choices on the About form.</summary>
public sealed record AboutPicture(IFormFile? File, string? Address, bool Remove);

public sealed class AdminAboutService(IHeritageTrailDb db, ImageUploadService uploads, AssetCleanup cleanup, PublicationMedia media)
{
    /// <summary>Loads every About page for the admin list.</summary>
    public async Task<AdminAboutPages> ListAsync()
    {
        var pages = await db.AboutPages.Find(FilterDefinition<AboutPage>.Empty).ToListAsync();
        return new AdminAboutPages { Pages = pages };
    }

    /// <summary>Finds one About page by its fixed address name.</summary>
    public async Task<AboutPage?> FindAsync(string slug) =>
        await db.AboutPages.Find(p => p.Slug == slug).FirstOrDefaultAsync();

    /// <summary>
    /// Saves the text and, when one was chosen, the picture. The page and its picture change together or not at
    /// all.
    /// </summary>
    public async Task<EditResult> SaveAsync(AboutPage page, long? revision, AboutPicture? picture = null)
    {
        var title = page.Title.Trim();
        var content = page.Content.Trim();
        if (title.Length == 0 || content.Length == 0)
            return EditResult.Error("Title and content are both required.");
        if (title.Length > 80 || content.Length > 20000)
            return EditResult.Error("Title must be 80 characters or fewer and content 20,000 characters or fewer.");

        var (chosen, uploaded, error) = await ChooseAsync(page.HeroImage, picture);
        if (error is not null) return error;

        // Compare with the revision from the original form, even if the controller just read a newer page.
        var target = Builders<AboutPage>.Filter.Eq(p => p.Id, page.Id) & EditRevision.Matches<AboutPage>(revision);
        var update = Builders<AboutPage>.Update
            .Inc(p => p.Revision, 1).Set(p => p.Title, title).Set(p => p.Content, content);
        var changed = chosen != page.HeroImage;
        if (changed) update = update.Set(p => p.HeroImage, chosen);

        var result = await db.CatalogueWriteAsync(async session =>
        {
            if (changed && !uploaded && !await cleanup.CanAttachAsync(session, chosen))
                return EditResult.Error("This upload is no longer available. Choose another file.");
            var previous = await db.AboutPages.FindOneAndUpdateAsync(session, target, update);
            if (previous is null) return EditResult.Conflict;
            if (uploaded) await cleanup.PublishAsync(session, chosen!);
            if (changed) await cleanup.RetireAsync(session, previous.HeroImage);
            return EditResult.Notice("About page updated.");
        });
        // The page was not saved, so the uploaded file must not be left behind.
        if (uploaded && result.Outcome != Outcome.Success) await cleanup.DiscardAsync(chosen);
        else await cleanup.DrainAsync();
        return result;
    }

    // A new file comes first, then a library address, then the "remove" box. Otherwise the picture stays.
    private async Task<(string? Url, bool Uploaded, EditResult? Error)> ChooseAsync(string? current, AboutPicture? picture)
    {
        if (picture?.File is { Length: > 0 } file)
        {
            var (url, error) = await uploads.SaveAsync(file);
            return url is null ? (null, false, EditResult.Error($"{file.FileName}: {error}")) : (url, true, null);
        }
        if (!string.IsNullOrWhiteSpace(picture?.Address))
        {
            var address = picture.Address.Trim();
            return address.Length > 500 || !await media.AvailableAsync(address)
                ? (null, false, EditResult.Error("Choose a verified original photograph. The file or its preview is unavailable."))
                : (address, false, null);
        }
        return (picture?.Remove == true ? null : current, false, null);
    }
}
