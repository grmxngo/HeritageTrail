using HeritageTrail.Web.Application.Common;

namespace HeritageTrail.Web.Presentation.Media;

/// <summary>
/// Resolves addresses inside the media library, including generated WebP thumbnails (/images/thumbs/).
/// </summary>
public static class MediaPaths
{
    /// <summary>Address prefix of every preview.</summary>
    public static string ThumbsRoot => DomainContracts.ThumbsPrefix;

    private static string ImagesRoot => DomainContracts.ImagesPrefix;

    /// <summary>
    /// Returns the preview address of a media-library photograph. Anything that has no preview — an uploaded
    /// file (/uploads/…, already a small WebP), a web address, null — is returned unchanged.
    /// </summary>
    public static string Thumb(string? path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith(ImagesRoot, StringComparison.Ordinal) || path.StartsWith(ThumbsRoot, StringComparison.Ordinal))
        {
            return path ?? "";
        }

        // "/images/sites/petra/img0.jpg" → "/images/thumbs/sites/petra/img0.webp"
        var dot = path.LastIndexOf('.');
        var name = dot > 0 ? path[..dot] : path;
        return ThumbsRoot + name[ImagesRoot.Length..] + ".webp";
    }
}
