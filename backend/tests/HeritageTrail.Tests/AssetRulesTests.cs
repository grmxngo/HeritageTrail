using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class AssetRulesTests
{
    private static FormFile File(byte[] bytes, string name) => new(new MemoryStream(bytes), 0, bytes.Length, "photo", name);

    private static byte[] Image(SKEncodedImageFormat format, int width = AssetRules.MinLongSide, int height = AssetRules.MinShortSide)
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
    public async Task NormalizeImage_ValidFile_EncodesWebP(string extension, SKEncodedImageFormat format)
    {
        var (image, error) = await AssetRules.PrepareAsync(File(Image(format), "photo" + extension));
        Assert.Null(error);
        Assert.NotNull(image);
        Assert.EndsWith(".webp", image.Key);
        using var codec = SKCodec.Create(new MemoryStream(image.Bytes));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(AssetRules.MinLongSide, codec.Info.Width);
    }

    [Theory]
    [InlineData(640, 400, true)]
    [InlineData(400, 640, true)]
    [InlineData(639, 400, false)]
    [InlineData(640, 399, false)]
    [InlineData(1, 1, false)]
    public async Task SmallPhoto_BelowTheLimit_IsRefusedWithItsSize(int width, int height, bool accepted)
    {
        var (image, error) = await AssetRules.PrepareAsync(File(Image(SKEncodedImageFormat.Png, width, height), "photo.png"));
        Assert.Equal(accepted, image is not null);
        if (!accepted) Assert.Contains($"{width} × {height}", error);
    }

    [Theory]
    [InlineData(192, 192, true)]
    [InlineData(500, 500, true)]
    [InlineData(600, 191, false)]
    public async Task ProfilePhoto_NeedsOnlyTheSizeItIsKeptIn(int width, int height, bool accepted)
    {
        var (image, error) = await AssetRules.PrepareAsync(File(Image(SKEncodedImageFormat.Png, width, height), "me.png"), avatar: true);
        Assert.Equal(accepted, image is not null);
        if (!accepted) Assert.Contains("192 × 192", error);
    }

    [Fact]
    public async Task NormalizeImage_InvalidFile_RejectsUpload()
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
