using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class AssetRulesTests
{
    private static FormFile File(byte[] bytes, string name) => new(new MemoryStream(bytes), 0, bytes.Length, "photo", name);

    private static byte[] Image(SKEncodedImageFormat format, int width = 16, int height = 16)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.ForestGreen);
        using var encoded = bitmap.Encode(format, 90);
        return encoded.ToArray();
    }

    [Theory]
    [InlineData(".jpg", SKEncodedImageFormat.Jpeg)]
    [InlineData(".png", SKEncodedImageFormat.Png)]
    [InlineData(".webp", SKEncodedImageFormat.Webp)]
    public async Task Valid_images_are_reencoded_as_webp(string extension, SKEncodedImageFormat format)
    {
        var (image, error) = await AssetRules.PrepareAsync(File(Image(format), "photo" + extension));
        Assert.Null(error);
        Assert.NotNull(image);
        Assert.EndsWith(".webp", image.Key);
        using var codec = SKCodec.Create(new MemoryStream(image.Bytes));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(16, codec.Info.Width);
    }

    [Fact]
    public async Task Rejects_fake_empty_mismatched_truncated_and_oversized_files()
    {
        var jpeg = Image(SKEncodedImageFormat.Jpeg, 500, 500);
        var invalid = new[] {
            File("<script>alert(1)</script>"u8.ToArray(), "photo.jpg"),
            File([], "photo.png"),
            File(Image(SKEncodedImageFormat.Png), "photo.jpg"),
            File(jpeg[..(jpeg.Length / 2)], "photo.jpg"),
            File(new byte[AssetRules.MaxBytes + 1], "photo.jpg"),
            File(Image(SKEncodedImageFormat.Png, 8193, 1), "photo.png"),
            File(Image(SKEncodedImageFormat.Png), "photo.svg")
        };
        foreach (var file in invalid)
        {
            var (image, error) = await AssetRules.PrepareAsync(file);
            Assert.Null(image);
            Assert.NotEmpty(error!);
        }
    }
}
