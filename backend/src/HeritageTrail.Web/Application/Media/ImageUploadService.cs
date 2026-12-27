using HeritageTrail.Web.Application.Abstractions;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Applies the upload policy before handing image bytes to storage.</summary>
public sealed class ImageUploadService(IAssetStore store, AssetCleanup cleanup, ILogger<ImageUploadService> logger)
{
    /// <summary>Validates, re-encodes to WebP, and stores an uploaded photograph, returning its public URL or a validation error.</summary>
    public async Task<(string? Url, string? Error)> SaveAsync(IFormFile file)
    {
        var (image, error) = await AssetRules.PrepareAsync(file);
        if (image is null) return (null, error);
        return await SavePreparedAsync(image);
    }

    internal async Task<(string? Url, string? Error)> SavePreparedAsync(PreparedImage image)
    {
        await cleanup.StageAsync(image.Key);
        try
        {
            return (await store.SaveAsync(image), null);
        }
        catch (Exception ex)
        {
            // A timed-out PUT may still finish. Leave its staged cleanup in place through the grace period.
            logger.LogWarning(ex, "Storage rejected upload {Key}", image.Key);
            return (null, "Image storage is unavailable. Please try again.");
        }
    }
}
