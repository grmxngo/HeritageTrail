using System.Globalization;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

public sealed class AdminSitesService(IHeritageTrailDb db, ImageUploadService uploads)
{
    private static readonly EditResult DuplicateSlug =
        EditResult.Invalid(nameof(SiteInput.Name), "A site with this name or address already exists. Choose another name or address.");

    public async Task<AdminSites> ListAsync(bool associated)
    {
        var sites = await db.Sites.Find(s => s.IsAssociated == associated).SortBy(s => s.Name).ToListAsync();
        var venues = await db.Events.Find(e => e.SiteId != null).Project(e => e.SiteId!).ToListAsync();
        return new AdminSites { Sites = sites, ProgrammeCounts = venues.CountBy(id => id).ToDictionary() };
    }

    public async Task<HeritageSite?> FindAsync(string id) =>
        await db.Sites.Find(s => s.Id == id).FirstOrDefaultAsync();

    public async Task<AdminSiteEdit> FormAsync(SiteInput? input = null, bool associated = false)
    {
        var categories = await db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        input ??= new SiteInput { Category = categories.FirstOrDefault()?.Name ?? "", IsAssociated = associated };
        return new AdminSiteEdit
        {
            Input = input,
            Categories = categories,
            Images = input.RetainedImages().Where(InputRules.IsSafeMediaUrl).ToList(),
            IsNew = string.IsNullOrWhiteSpace(input.Id)
        };
    }

    public async Task<EditResult> SaveAsync(SiteInput input)
    {
        var id = InputRules.CleanOptional(input.Id);
        if (id is not null && !ObjectId.TryParse(id, out _)) return EditResult.Missing;

        var category = input.Category.Trim();
        if (!await db.Categories.Find(c => c.Name == category).AnyAsync())
            return EditResult.Invalid(nameof(input.Category), "Choose a category.");

        var slug = Slug.Create(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (await db.Sites.Find(s => s.Slug == slug && s.Id != id).AnyAsync())
            return DuplicateSlug;

        var images = input.RetainedImages();
        if (images.Any(image => !InputRules.IsSafeMediaUrl(image)))
            return EditResult.Invalid(nameof(input.ImagesCsv), "One or more image addresses are invalid.");

        if (!TryParseCoordinate(input.Lat, 90, out var latitude))
            return EditResult.Invalid(nameof(input.Lat), "Latitude must be a number between -90 and 90.");
        if (!TryParseCoordinate(input.Lon, 180, out var longitude))
            return EditResult.Invalid(nameof(input.Lon), "Longitude must be a number between -180 and 180.");

        foreach (var (field, value, label) in new[]
                 {
                     (nameof(input.Video), input.Video, "film"),
                     (nameof(input.ExplainerVideo), input.ExplainerVideo, "explainer film")
                 })
        {
            if (!string.IsNullOrWhiteSpace(value) && !InputRules.IsSafeMediaUrl(value))
                return EditResult.Invalid(field, $"Enter a valid {label} address.");
        }

        var savedNow = new List<string>();
        async Task CleanupSavedAsync()
        {
            foreach (var saved in savedNow) await uploads.DeleteAsync(saved);
        }

        foreach (var photo in input.Photos ?? new List<IFormFile>())
        {
            if (photo is null || photo.Length == 0) continue;
            var (url, error) = await uploads.SaveAsync(photo);
            if (url is null)
            {
                await CleanupSavedAsync();
                return EditResult.Invalid(nameof(input.Photos), $"{photo.FileName}: {error}");
            }
            savedNow.Add(url);
        }

        images.AddRange(savedNow);
        // Only a new form gets a generated ID. A stale edit must never recreate a deleted record.
        var key = id ?? ObjectId.GenerateNewId().ToString();
        var update = Builders<HeritageSite>.Update
            .Set(site => site.Name, input.Name.Trim())
            .Set(site => site.Slug, slug)
            .Set(site => site.Category, category)
            .Set(site => site.Location, input.Location.Trim())
            .Set(site => site.HistoricalBackground, input.HistoricalBackground.Trim())
            .Set(site => site.ArchitectureSignificance, input.ArchitectureSignificance.Trim())
            .Set(site => site.CulturalBackground, InputRules.CleanOptional(input.CulturalBackground))
            .Set(site => site.Story, InputRules.CleanOptional(input.Story))
            .Set(site => site.Images, images)
            .Set(site => site.Facts, SiteInput.SplitLines(input.FactsText))
            .Set(site => site.Video, InputRules.CleanOptional(input.Video))
            .Set(site => site.ExplainerVideo, InputRules.CleanOptional(input.ExplainerVideo))
            .Set(site => site.IsAssociated, input.IsAssociated)
            .Set(site => site.Timeline, SiteInput.ParseTimeline(input.TimelineText))
            .Set(site => site.Quote, SiteInput.ParseQuote(input.QuoteText))
            .Set(site => site.GuideName, InputRules.CleanOptional(input.GuideName))
            .Set(site => site.Lat, latitude)
            .Set(site => site.Lon, longitude)
            .SetOnInsert(site => site.CreatedAt, DateTime.UtcNow);

        HeritageSite? previous;
        try
        {
            previous = await db.Sites.FindOneAndUpdateAsync(
                item => item.Id == key, update, new FindOneAndUpdateOptions<HeritageSite> { IsUpsert = id is null });
            if (id is not null && previous is null)
            {
                await CleanupSavedAsync();
                return EditResult.Missing;
            }
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            await CleanupSavedAsync();
            return DuplicateSlug;
        }

        foreach (var image in previous?.Images.Except(images) ?? [])
        {
            await uploads.DeleteIfUnusedAsync(db, image);
        }
        return EditResult.Saved;
    }

    public async Task<(HeritageSite? Site, bool InUse)> DeleteAsync(string id)
    {
        var site = await FindAsync(id);
        if (site is null) return (null, false);
        if (await db.Events.Find(e => e.SiteId == id).AnyAsync()) return (site, true);

        await db.Gallery.UpdateManyAsync(g => g.RefType == "site" && g.RefId == id,
            Builders<GalleryItem>.Update.Unset(g => g.RefId));
        await db.Sites.DeleteOneAsync(s => s.Id == id);
        await db.Invitations.DeleteManyAsync(i => i.SiteId == id);
        foreach (var image in site.Images)
            await uploads.DeleteIfUnusedAsync(db, image);
        return (site, false);
    }

    /// <summary>Reads an optional coordinate; empty text is accepted as "not given".</summary>
    private static bool TryParseCoordinate(string? text, double limit, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return false;
        if (!double.IsFinite(number) || Math.Abs(number) > limit) return false;
        value = number;
        return true;
    }
}
