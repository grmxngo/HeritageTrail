using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

public sealed partial class SpecTests
{
    [Theory]
    [InlineData("sites", "coordinates")]
    [InlineData("sites", "bytes")]
    [InlineData("sites", "interrupt")]
    [InlineData("events", "dates")]
    [InlineData("events", "site")]
    [InlineData("events", "bytes")]
    [InlineData("events", "interrupt")]
    public async Task Failed_edit_preserves_the_published_record_and_only_a_valid_retry_replaces_media(
        string collection, string failure)
    {
        var isSite = collection == "sites";
        var slug = "edit-" + Guid.NewGuid().ToString("N");
        var old = TestAssetStore.BaseUrl + slug + ".webp";
        var site = new HeritageSite { Slug = slug, Name = "Old site", Category = "Temples", Images = [old] };
        var ev = new Event { Slug = slug, Title = "Old event", PosterUrl = old, SiteId = site.Id };
        var id = isSite ? site.Id : ev.Id;
        var admin = "/admin/" + collection;
        var detail = "/api/v1/" + collection + "/" + slug;
        var assets = _factory.Assets;
        assets.Objects[old] = PixelPng;
        var originalKeys = assets.Objects.Keys.Order().ToArray();
        try
        {
            await _db.Sites.InsertOneAsync(site);
            if (!isSite) await _db.Events.InsertOneAsync(ev);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, $"{admin}/{id}/edit");
            var fields = isSite ? SiteForm(token, "New site", slug, "Rome") : new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Input.Slug"] = slug,
                ["Input.Title"] = "New event", ["Input.Type"] = "walk", ["Input.SiteId"] = site.Id,
                ["Input.TimeZone"] = "UTC", ["Input.StartDate"] = "2030-03-02T11:00",
                ["Input.EndDate"] = "2030-03-02T12:00", ["Input.PosterUrl"] = old
            };
            fields["Input.Id"] = id;
            if (isSite)
            {
                fields["Input.ImagesCsv"] = old;
                fields["Input.RemoveImages"] = old;
            }
            async Task<HttpResponseMessage> Edit(bool invalid)
            {
                var posted = new Dictionary<string, string>(fields);
                if (invalid && failure == "coordinates") posted["Input.Lat"] = "91";
                if (invalid && failure == "dates") posted["Input.EndDate"] = posted["Input.StartDate"];
                if (invalid && failure == "site") posted["Input.SiteId"] = ObjectId.GenerateNewId().ToString();
                if (invalid && failure == "interrupt") assets.WritesBeforeFailure = isSite ? 1 : 0;
                using var body = new MultipartFormDataContent();
                foreach (var (key, value) in posted) body.Add(new StringContent(value), key);
                var field = isSite ? "Input.Photos" : "Input.Poster";
                if (isSite && invalid) body.Add(new ByteArrayContent(PixelPng), field, "first.png");
                var bytes = invalid && failure == "bytes" ? "damaged"u8.ToArray() : PixelPng;
                body.Add(new ByteArrayContent(bytes), field, "photo.png");
                return await _client.PostAsync(admin, body);
            }

            var before = await _client.GetStringAsync(detail);
            using var rejected = await Edit(true);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            var html = await rejected.Content.ReadAsStringAsync();
            Assert.Contains(failure switch
            {
                "interrupt" => "Image storage is unavailable", "bytes" => "file content does not match",
                "dates" => "end date must be after", "site" => "Choose a site from the list",
                _ => "Latitude must be a number"
            }, html);
            Assert.Equal(before, await _client.GetStringAsync(detail));
            Assert.Equal(originalKeys, assets.Objects.Keys.Order());
            assets.WritesBeforeFailure = null;
            using var saved = await Edit(false);
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
            using var result = Json(await _client.GetStringAsync(detail));
            var row = result.RootElement;
            Assert.Equal(isSite ? "New site" : "New event", row.GetProperty(isSite ? "name" : "title").GetString());
            var url = isSite ? row.GetProperty("images")[0].GetString() : row.GetProperty("posterUrl").GetString();
            Assert.NotNull(url);
            Assert.True(assets.Objects.ContainsKey(url));
            Assert.Equal(!isSite, assets.Objects.ContainsKey(old));
            if (isSite) Assert.Equal(url, Assert.Single((await _db.Sites.Find(s => s.Id == id).SingleAsync()).Images));
            else Assert.Equal(url, (await _db.Events.Find(e => e.Id == id).SingleAsync()).PosterUrl);
        }
        finally
        {
            assets.WritesBeforeFailure = null;
            await _db.Events.DeleteOneAsync(e => e.Id == ev.Id);
            await _db.Sites.DeleteOneAsync(s => s.Id == site.Id);
            foreach (var url in assets.Objects.Keys.Except(originalKeys)) await assets.DeleteAsync(url);
            await assets.DeleteAsync(old);
        }
    }
}
