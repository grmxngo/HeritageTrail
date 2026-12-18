using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class ImageUploadServiceTests
{
    [Fact]
    public async Task Invalid_upload_never_reaches_storage()
    {
        var store = new RecordingStore();
        var bytes = "<script>invalid</script>"u8.ToArray();
        var result = await new ImageUploadService(store, NullLogger<ImageUploadService>.Instance).SaveAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "photo.jpg"));
        Assert.Null(result.Url);
        Assert.NotNull(result.Error);
        Assert.Null(store.Image);
    }

    [Fact]
    public async Task Storage_receives_normalized_image_and_its_url_is_returned()
    {
        using var bitmap = new SKBitmap(10, 10);
        bitmap.Erase(SKColors.ForestGreen);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        var bytes = png.ToArray();
        var store = new RecordingStore();
        var result = await new ImageUploadService(store, NullLogger<ImageUploadService>.Instance).SaveAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "original.png"));
        Assert.Null(result.Error);
        Assert.Equal("https://images.example.test/" + store.Image!.Key, result.Url);
        Assert.EndsWith(".webp", store.Image.Key);
        using var codec = SKCodec.Create(new MemoryStream(store.Image.Bytes));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
    }

    private sealed class RecordingStore : IAssetStore
    {
        public PreparedImage? Image { get; private set; }

        public Task<string> SaveAsync(PreparedImage image)
        {
            Image = image;
            return Task.FromResult("https://images.example.test/" + image.Key);
        }
        public Task DeleteAsync(string? url) => Task.CompletedTask;
    }
}
