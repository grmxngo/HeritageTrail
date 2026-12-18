using HeritageTrail.Web.Application.Abstractions;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Applies the upload policy before handing image bytes to storage.</summary>
public sealed class ImageUploadService(IAssetStore store, ILogger<ImageUploadService> logger)
{
    /// <summary>Validates, re-encodes to WebP, and stores an uploaded photograph, returning its public URL or a validation error.</summary>
    public async Task<(string? Url, string? Error)> SaveAsync(IFormFile file)
    {
        var (image, error) = await AssetRules.PrepareAsync(file);
        if (image is null) return (null, error);
        try
        {
            return (await store.SaveAsync(image), null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Storage rejected upload {Key}", image.Key);
            return (null, "Image storage is unavailable. Please try again.");
        }
    }

    /// <summary>Deletes a previously uploaded asset if its URL belongs to the configured store.</summary>
    public async Task DeleteAsync(string? url)
    {
        if (url is null) return;
        try
        {
            await store.DeleteAsync(url);
        }
        catch (Exception ex)
        {
            // A cleanup failure must not turn a committed edit into an apparent save failure.
            logger.LogWarning(ex, "Could not remove an unused image. Check the storage service.");
        }
    }

    // An uploaded photograph can be reused across the gallery, a site, a programme and About.
    public async Task DeleteIfUnusedAsync(IHeritageTrailDb db, string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith("/images/", StringComparison.Ordinal)) return;
        if (await db.Gallery.Find(g => g.ImageUrl == url).AnyAsync() ||
            await db.Sites.Find(s => s.Images.Contains(url)).AnyAsync() ||
            await db.Events.Find(e => e.PosterUrl == url).AnyAsync() ||
            await db.AboutPages.Find(p => p.HeroImage == url).AnyAsync()) return;

        await DeleteAsync(url);
    }
}
