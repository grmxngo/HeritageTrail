using System.Net;
using System.Text;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class GalleryTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Gallery_missing_caption_preserves_existing_uploaded_image()
    {
        var key = Guid.NewGuid().ToString("N") + ".webp";
        var image = TestAssetStore.BaseUrl + key;
        _factory.Assets.Objects[image] = "existing image"u8.ToArray();
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, "/admin/gallery");
            var before = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
            var response = await _client.PostAsync("/admin/gallery", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["caption"] = " ",
                ["imageUrl"] = image
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.True(_factory.Assets.Objects.ContainsKey(image));
            Assert.Equal(before, await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty));
            Assert.Contains("Enter a caption", await _client.GetStringAsync("/admin/gallery"));
        }
        finally
        {
            await _factory.Assets.DeleteAsync(image);
        }
    }

    [Fact]
    public async Task Upload_Exe_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/gallery");

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        content.Add(new StringContent("Evil upload"), "caption");
        content.Add(new StringContent("site"), "refType");
        content.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("MZ fake exe")), "photo", "evil.exe");

        await _client.PostAsync("/admin/gallery", content);

        var after = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
        Assert.Equal(before, after);

        var page = await _client.GetStringAsync("/admin/gallery");
        Assert.Contains("Only jpg, png and webp", page);
    }

    [Fact]
    public async Task Upload_Png_IsAcceptedAndServed()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/gallery");

        // 1x1 transparent PNG
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        content.Add(new StringContent("Uploaded pixel"), "caption");
        content.Add(new StringContent("site"), "refType");
        content.Add(new ByteArrayContent(png), "photo", "pixel.png");

        await _client.PostAsync("/admin/gallery", content);

        var item = await _db.Gallery.Find(g => g.Caption == "Uploaded pixel").FirstOrDefaultAsync();
        Assert.NotNull(item);
        Assert.StartsWith(TestAssetStore.BaseUrl, item.ImageUrl);
        Assert.EndsWith(".webp", item.ImageUrl);

        var bytes = _factory.Assets.Objects[item.ImageUrl];
        Assert.True(bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8));
        Assert.True(bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8));
    }
}
