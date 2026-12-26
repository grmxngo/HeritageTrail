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
    /// Saves the text and the chosen pictures: the main one, and those named in the text by their current address.
    /// The page and its pictures change together or not at all.
    /// </summary>
    public async Task<EditResult> SaveAsync(AboutPage page, long? revision, AboutPicture? picture = null,
        IReadOnlyDictionary<string, IFormFile>? replacements = null)
    {
        var title = page.Title.Trim();
        var content = page.Content.Trim();
        if (title.Length == 0 || content.Length == 0)
            return EditResult.Error("Title and content are both required.");
        if (title.Length > 80 || content.Length > 20000)
            return EditResult.Error("Title must be 80 characters or fewer and content 20,000 characters or fewer.");

        var (chosen, uploaded, error) = await ChooseAsync(page.HeroImage, picture);
        if (error is not null) return error;
        List<string> stored = uploaded ? [chosen!] : [];
        foreach (var (current, file) in replacements ?? new Dictionary<string, IFormFile>())
        {
            if (file.Length == 0 || AboutText.Pictures(content).All(item => item.Address != current)) continue;
            var (url, problem) = await uploads.SaveAsync(file);
            if (url is null)
            {
                foreach (var unused in stored) await cleanup.DiscardAsync(unused);
                return EditResult.Error($"{file.FileName}: {problem}");
            }
            stored.Add(url);
            content = AboutText.Replace(content, current, url);
        }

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
            foreach (var address in AboutText.Uploads(content).Except(stored))
                if (!await cleanup.CanAttachAsync(session, address))
                    return EditResult.Error($"The picture {address} is no longer available. Upload it again.");
            var previous = await db.AboutPages.FindOneAndUpdateAsync(session, target, update);
            if (previous is null) return EditResult.Conflict;
            foreach (var url in stored) await cleanup.PublishAsync(session, url);
            if (changed) await cleanup.RetireAsync(session, previous.HeroImage);
            foreach (var old in AboutText.Uploads(previous.Content).Except(AboutText.Uploads(content)))
                if (old != previous.HeroImage || !changed) await cleanup.RetireAsync(session, old);
            return EditResult.Notice("About page updated.");
        });
        // The page was not saved, so the uploaded files must not be left behind.
        if (result.Outcome != Outcome.Success)
            foreach (var url in stored) await cleanup.DiscardAsync(url);
        await cleanup.DrainAsync();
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
