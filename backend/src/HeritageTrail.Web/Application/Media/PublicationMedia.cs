using System.Text.RegularExpressions;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Application.Media;

public enum MediaUse { Photograph, Poster, Film }

/// <summary>Limit staff choices to the media library and check availability before publication.</summary>
public sealed class PublicationMedia(IAssetStore store, StorageConfig config, ILogger<PublicationMedia> logger)
{
    private readonly HashSet<string> _library = File.ReadLines(
        Path.Combine(AppContext.BaseDirectory, "Content", "media-library.txt")).ToHashSet();

    public IEnumerable<string> Photos => _library.Where(x => x.EndsWith(".jpg")).Order();
    public IEnumerable<string> Films => _library.Where(x => x.EndsWith(".webm")).Order();

    public async Task<bool> AvailableAsync(string path, MediaUse use = MediaUse.Photograph)
    {
        try
        {
            if (use != MediaUse.Film && config.UploadKey(path) is { } key)
                return await store.AvailableAsync(key, "image/webp");

            if (use == MediaUse.Film)
                return _library.Contains(path) && path.EndsWith(".webm", StringComparison.Ordinal)
                    && await store.AvailableAsync("catalogue" + path, "video/webm")
                    && await store.AvailableAsync("catalogue" + Path.ChangeExtension(path, ".webp"), "image/webp");

            // Programme-specific crops need not appear in the general photo picker.
            if (!path.EndsWith(".jpg", StringComparison.Ordinal) || (!_library.Contains(path) &&
                !(use == MediaUse.Poster && Regex.IsMatch(path, @"\A/images/events/[a-z0-9-]+\.jpg\z"))))
                return false;

            var thumb = MediaPaths.Thumb(path);
            return await store.AvailableAsync("catalogue" + path, "image/jpeg")
                && (thumb == path || await store.AvailableAsync("catalogue" + thumb, "image/webp"));
        }
        catch (Exception ex) when (ex is Amazon.Runtime.AmazonClientException or Amazon.Runtime.AmazonServiceException
            or IOException or HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not verify a publication asset.");
            return false;
        }
    }
}
