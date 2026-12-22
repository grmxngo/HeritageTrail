using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class ImageUploadServiceTests(TestAppFactory factory)
{
    [Fact]
    public async Task Upload_InvalidImage_SkipsStorage()
    {
        var store = new RecordingStore();
        var bytes = "<script>invalid</script>"u8.ToArray();
        var result = await new ImageUploadService(store, factory.Services.GetRequiredService<AssetCleanup>(), NullLogger<ImageUploadService>.Instance).SaveAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "photo.jpg"));
        Assert.Null(result.Url);
        Assert.NotNull(result.Error);
        Assert.Null(store.Image);
    }

    [Fact]
    public async Task Upload_ValidImage_StoresNormalizedFileAndReturnsUrl()
    {
        using var bitmap = new SKBitmap(10, 10);
        bitmap.Erase(SKColors.ForestGreen);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        var bytes = png.ToArray();
        var store = new RecordingStore();
        var result = await new ImageUploadService(store, factory.Services.GetRequiredService<AssetCleanup>(), NullLogger<ImageUploadService>.Instance).SaveAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "original.png"));
        Assert.Null(result.Error);
        Assert.Equal("https://images.example.test/" + store.Image!.Key, result.Url);
        Assert.EndsWith(".webp", store.Image.Key);
        using var codec = SKCodec.Create(new MemoryStream(store.Image.Bytes));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        await factory.Services.GetRequiredService<AssetCleanup>().DiscardAsync(TestAssetStore.BaseUrl + store.Image.Key);
    }

    private sealed class RecordingStore : IAssetStore
    {
        public PreparedImage? Image { get; private set; }

        public Task<string> SaveAsync(PreparedImage image)
        {
            Image = image;
            return Task.FromResult("https://images.example.test/" + image.Key);
        }
        public Task<bool> VerifyAsync(string key, string contentType, string? expectedHash) => Task.FromResult(key == Image?.Key);
        public Task DeleteAsync(string? url) => Task.CompletedTask;
    }
}
