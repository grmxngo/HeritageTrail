using System.Text.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Application.Media;

public enum MediaUse { Photograph, Poster, Film }

/// <summary>Check the bytes required by the chosen use against the credited catalogue or managed storage.</summary>
public sealed class PublicationMedia(IAssetStore store, StorageConfig config, ILogger<PublicationMedia> logger)
{
    private sealed record Entry(string Sha256, Dictionary<string, string>? Derivatives);
    private readonly Dictionary<string, Entry> _entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Content", "media-credits.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("Missing media register.");

    public IEnumerable<string> Photos => _entries.Keys.Where(x => x.StartsWith("/images/")).Order();
    public IEnumerable<string> Films => _entries.Keys.Where(x => x.EndsWith(".webm")).Order();

    /// <summary>
    /// True when the file and its preview are in storage and unchanged. Staff cannot publish a broken picture or
    /// film.
    /// </summary>
    public async Task<bool> AvailableAsync(string path, MediaUse use = MediaUse.Photograph)
    {
        try
        {
            if (use != MediaUse.Film && config.UploadKey(path) is { } key)
                return await store.VerifyAsync(key, "image/webp", null);
            if (use == MediaUse.Film)
            {
                if (!path.EndsWith(".webm", StringComparison.Ordinal) || !_entries.TryGetValue(path, out var film) ||
                    !await MatchesAsync(path, film.Sha256)) return false;
                foreach (var derivative in film.Derivatives ?? [])
                    if (!await MatchesAsync(derivative.Key, derivative.Value)) return false;
                return true;
            }

            if (!path.StartsWith("/images/", StringComparison.Ordinal) ||
                !path.EndsWith(".jpg", StringComparison.Ordinal)) return false;
            if (!_entries.TryGetValue(path, out var photo))
            {
                // A full-size programme crop can be credited under its source photograph.
                // Only the poster slot can use it. Its preview must belong to that same credit.
                if (use != MediaUse.Poster || !path.StartsWith("/images/events/", StringComparison.Ordinal)) return false;
                var source = _entries.Values.FirstOrDefault(e => e.Derivatives?.ContainsKey(path) == true);
                if (source?.Derivatives is not { } files) return false;
                photo = new Entry(files[path], files);
            }
            var thumb = MediaPaths.Thumb(path);
            if (!await MatchesAsync(path, photo.Sha256)) return false;
            return thumb == path || (photo.Derivatives?.TryGetValue(thumb, out var digest) == true &&
                await MatchesAsync(thumb, digest));
        }
        catch (Exception ex) when (ex is Amazon.Runtime.AmazonClientException or Amazon.Runtime.AmazonServiceException
            or IOException or HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not verify a publication asset.");
            return false;
        }
    }

    // Compares the stored file with the fingerprint in the media register.
    private Task<bool> MatchesAsync(string path, string hash) => store.VerifyAsync("catalogue" + path,
        Path.GetExtension(path) switch
        {
            ".jpg" => "image/jpeg",
            ".webp" => "image/webp",
            ".webm" => "video/webm",
            _ => throw new InvalidDataException("Unsupported catalogue type.")
        }, hash);
}
