using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class CatalogueEditTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData("sites", "timeline")]
    [InlineData("sites", "quote")]
    [InlineData("sites", "coordinates")]
    [InlineData("sites", "nan")]
    [InlineData("sites", "longitude")]
    [InlineData("sites", "film")]
    [InlineData("sites", "category")]
    [InlineData("events", "poster")]
    [InlineData("sites", "bytes")]
    [InlineData("sites", "interrupt")]
    [InlineData("events", "dates")]
    [InlineData("events", "site")]
    [InlineData("events", "bytes")]
    [InlineData("events", "interrupt")]
    [InlineData("sites", "deleted")]
    [InlineData("events", "deleted")]
    public async Task Save_FailedEdit_PreservesPublishedMedia(
        string collection, string failure)
    {
        var isSite = collection == "sites";
        var slug = "edit-" + Guid.NewGuid().ToString("N");
        var old = TestAssetStore.BaseUrl + Guid.NewGuid().ToString("N") + ".webp";
        var site = new HeritageSite { CreatedAt = DateTime.UnixEpoch, Slug = slug, Name = "Old site", Category = "Temples", Images = [old] };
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
                ["Input.Description"] = "Tour of the gates", ["Input.Venue"] = "Gate", ["Input.GuideName"] = "",
                ["Input.ItineraryText"] = "Meet at the gate", ["Input.MeetingTime"] = "",
                ["Input.Title"] = "New event", ["Input.Type"] = "walk", ["Input.SiteId"] = site.Id,
                ["Input.TimeZone"] = "UTC", ["Input.StartDate"] = "2030-03-02T11:00",
                ["Input.EndDate"] = "2030-03-02T12:00", ["Input.PosterUrl"] = old
            };
            fields["Input.Id"] = id;
            fields["Input.Revision"] = "0";
            if (isSite)
            {
                fields["Input.ImagesCsv"] = old;
                fields["Input.RemoveImages"] = old;
            }
            async Task<HttpResponseMessage> Edit(bool invalid)
            {
                var posted = new Dictionary<string, string>(fields);
                if (invalid && failure == "timeline") posted["Input.TimelineText"] = "1200 | Founded\n\n1460 - Rebuilt";
                if (invalid && failure == "quote") posted["Input.QuoteText"] = "No source | ";
                if (invalid && failure == "coordinates") posted["Input.Lat"] = "91";
                if (invalid && failure == "nan") posted["Input.Lat"] = "NaN";
                if (invalid && failure == "longitude") posted["Input.Lon"] = "-181";
                if (invalid && failure == "film") posted["Input.Video"] = "invalid";
                if (invalid && failure == "category") posted["Input.Category"] = "Unknown category";
                if (invalid && failure == "poster") posted["Input.PosterUrl"] = "invalid";
                if (invalid && failure == "dates")
                {
                    posted["Input.EndDate"] = posted["Input.StartDate"];
                    posted["Input.RemovePoster"] = "true";
                }
                if (invalid && failure == "site") posted["Input.SiteId"] = ObjectId.GenerateNewId().ToString();
                if (invalid && failure == "interrupt") assets.WritesBeforeFailure = isSite ? 1 : 0;
                using var body = new MultipartFormDataContent();
                foreach (var (key, value) in posted) body.Add(new StringContent(value), key);
                if (isSite)
                    for (var i = 0; i < (invalid ? 2 : 1); i++)
                    {
                        body.Add(new StringContent($"Test tower {i}"), $"Input.NewNotes[{i}].Description");
                        body.Add(new StringContent("Test archive"), $"Input.NewNotes[{i}].Credit");
                        body.Add(new StringContent("Original photograph"), $"Input.NewNotes[{i}].Source");
                    }
                var field = isSite ? "Input.Photos" : "Input.Poster";
                if (isSite && invalid) body.Add(new ByteArrayContent(PixelPng), field, "first.png");
                var bytes = invalid && failure == "bytes" ? "damaged"u8.ToArray() : PixelPng;
                if (!invalid || failure != "poster") body.Add(new ByteArrayContent(bytes), field, "photo.png");
                return await _client.PostAsync(admin, body);
            }

            if (failure == "deleted")
            {
                if (isSite) await _db.Sites.DeleteOneAsync(s => s.Id == id);
                else await _db.Events.DeleteOneAsync(e => e.Id == id);
                using var stale = await Edit(false);
                Assert.Equal(HttpStatusCode.NotFound, stale.StatusCode);
                var draft = await stale.BodyAsync();
                Assert.Contains("Copy your draft", draft);
                Assert.Contains(isSite ? "New site" : "New event", draft);
                Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(detail)).StatusCode);
                Assert.Equal(originalKeys, assets.Objects.Keys.Order());
                return;
            }

            var before = await _client.GetStringAsync(detail);
            using var rejected = await Edit(true);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            var html = await rejected.Content.ReadAsStringAsync();
            Assert.Contains(failure switch
            {
                "timeline" => "Timeline line 3", "quote" => "quotation | source",
                "interrupt" => "Image storage is unavailable", "bytes" => "file content does not match",
                "dates" => "end date must be after", "site" => "Choose a site from the list",
                "longitude" => "Longitude must be a number", "film" => "Enter a valid film address",
                "category" => "Choose a category", "poster" => "Enter a valid image address",
                _ => "Latitude must be a number"
            }, html);
            // The visibly checked removal must survive a validation round trip.
            if (failure == "coordinates")
                Assert.Contains(html.Split('<'), tag => tag.Contains("name=\"Input.RemoveImages\"") && tag.Contains("checked"));
            if (failure == "dates")
                Assert.Contains(html.Split('<'), tag => tag.Contains("name=\"Input.RemovePoster\"") && tag.Contains("checked"));
            if (failure == "timeline") Assert.Contains("1460 - Rebuilt", html);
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
            if (isSite)
            {
                var published = await _db.Sites.Find(s => s.Id == id).SingleAsync();
                Assert.Equal(DateTime.UnixEpoch, published.CreatedAt);
                Assert.Equal(url, Assert.Single(published.Images));
            }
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
