using SkiaSharp;

namespace HeritageTrail.Web.Application.Media;

/// <summary>
/// Validates and normalises an uploaded image before it is stored.
/// </summary>
/// <remarks>
/// An upload is untrusted input: the file name can lie about its type and the bytes can be anything. So the
/// file is never trusted by name — it is fully decoded, and only a genuine, intact JPEG, PNG or WebP that is
/// a still image of a sane size is accepted. It is then re-encoded as WebP: stripping everything except the
/// pixels (no scripts, no metadata), applying the camera's orientation flag so phone photos appear upright,
/// and giving every upload the same safe format. A file renamed "photo.jpg" that is really a program fails at
/// the decode step.
/// </remarks>
public static class AssetRules
{
    public static bool IsUploadKey(string key) =>
        System.Text.RegularExpressions.Regex.IsMatch(key, @"\A[0-9a-f]{32}\.webp\z");

    /// <summary>Largest upload accepted: 5 MB.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Largest total of one form with its files. The web server accepts just as much.</summary>
    public const int MaxRequestBytes = 30_000_000;

    /// <summary>Smallest photograph that still looks sharp on a page, whichever way it is turned.</summary>
    public const int MinLongSide = 640, MinShortSide = 400;

    /// <summary>Side of the square a profile photo is kept in. A smaller one would have to be enlarged.</summary>
    public const int AvatarSide = 192;

    /// <summary>Pixel budget (24 megapixels) that keeps decoding memory bounded.</summary>
    private const long MaxPixels = 24_000_000;

    /// <summary>
    /// Checks one upload and returns the prepared image, or the reason it was refused as text for the admin.
    /// </summary>
    public static async Task<(PreparedImage? Image, string? Error)> PrepareAsync(IFormFile file, bool avatar = false)
    {
        // 1. The extension decides which decoder we expect; the actual bytes are checked against it in step 4.
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var expected = extension switch
        {
            ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg,
            ".png" => SKEncodedImageFormat.Png,
            ".webp" => SKEncodedImageFormat.Webp,
            _ => (SKEncodedImageFormat?)null
        };
        if (expected is null) return (null, "Only jpg, png and webp images are allowed.");

        // 2. Size declared by the browser. It is only a first filter; the real size is counted while reading.
        if (file.Length is <= 0 or > MaxBytes) return (null, "Choose a non-empty image of 5 MB or smaller.");

        // 3. Read the bytes in chunks and stop as soon as the limit is crossed, so a body that lies about its
        //    length cannot make the server buffer an unlimited amount of data.
        using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxBytes) return (null, "Image must be 5 MB or smaller.");
            buffer.Write(chunk, 0, read);
        }

        // 4. Ask the decoder what the bytes really are. A file whose content is not the format its name claims
        //    is refused here.
        using var data = SKData.CreateCopy(buffer.ToArray());
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != expected)
            return (null, "The file content does not match its image extension.");

        // 5. Dimensions: refuse zero-sized, absurdly large or animated images before allocating pixel memory.
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > 8192 || info.Height > 8192 || (long)info.Width * info.Height > MaxPixels)
            return (null, "Image dimensions must be at most 8192 pixels per side and 24 megapixels.");
        var (longSide, shortSide) = avatar ? (AvatarSide, AvatarSide) : (MinLongSide, MinShortSide);
        if (Math.Max(info.Width, info.Height) < longSide || Math.Min(info.Width, info.Height) < shortSide)
            return (null, $"This image is {info.Width} × {info.Height} pixels and would look blurred. Choose one of at least {longSide} × {shortSide}.");
        if (codec.FrameCount > 1) return (null, "Upload a still image, not an animation.");

        // 6. Decode every pixel. A truncated or damaged file fails here instead of producing a broken image.
        using var bitmap = new SKBitmap(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            return (null, "The image is incomplete or damaged.");

        // 7. Apply the orientation the camera recorded (phones often store a photo rotated and note it in metadata).
        //    Four of the eight orientations swap width and height, so the target canvas is chosen accordingly.
        var swapped = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        using var normalized = new SKBitmap(swapped ? info.Height : info.Width, swapped ? info.Width : info.Height);
        using (var canvas = new SKCanvas(normalized))
        {
            switch (codec.EncodedOrigin)
            {
                case SKEncodedOrigin.TopRight: canvas.Translate(info.Width, 0); canvas.Scale(-1, 1); break;
                case SKEncodedOrigin.BottomRight: canvas.Translate(info.Width, info.Height); canvas.RotateDegrees(180); break;
                case SKEncodedOrigin.BottomLeft: canvas.Translate(0, info.Height); canvas.Scale(1, -1); break;
                case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
                case SKEncodedOrigin.RightTop: canvas.Translate(info.Height, 0); canvas.RotateDegrees(90); break;
                case SKEncodedOrigin.RightBottom: canvas.Translate(info.Height, info.Width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
                case SKEncodedOrigin.LeftBottom: canvas.Translate(0, info.Width); canvas.RotateDegrees(270); break;
            }
            canvas.DrawBitmap(bitmap, 0, 0);
        }

        // Keep only a small centre crop for private avatars, never the original upload.
        if (avatar)
        {
            const int size = AvatarSide;
            var edge = Math.Min(normalized.Width, normalized.Height);
            var square = SKRect.Create((normalized.Width - edge) / 2f, (normalized.Height - edge) / 2f, edge, edge);
            using var thumbnail = new SKBitmap(size, size);
            using var canvas = new SKCanvas(thumbnail);
            canvas.Clear(SKColors.Transparent);
            using var image = SKImage.FromBitmap(normalized);
            canvas.DrawImage(image, square, SKRect.Create(size, size), new SKSamplingOptions(SKFilterMode.Linear));
            using var webp = thumbnail.Encode(SKEncodedImageFormat.Webp, 85);
            if (webp is null) return (null, "Could not prepare the profile photo.");
            return (new PreparedImage("avatar.webp", webp.ToArray()), null);
        }

        // 8. Re-encode as WebP under a new random name. The random name means an upload can never overwrite an
        //    existing file, and WebP gives a small file that every current browser displays.
        using var encoded = normalized.Encode(SKEncodedImageFormat.Webp, 90);
        if (encoded is null || encoded.Size > MaxBytes) return (null, "The processed image exceeds 5 MB. Choose a smaller image.");
        return (new PreparedImage($"{Guid.NewGuid():N}.webp", encoded.ToArray()), null);
    }
}
