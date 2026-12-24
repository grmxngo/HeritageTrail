using System.Net;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class CatalogueReadTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Seed_InterruptedImport_ResumesWithoutOverwritingEdits()
    {
        var config = _factory.Services.GetRequiredService<EnvironmentConfig>() with
        {
            Database = "heritagetrail_test_resume_" + Guid.NewGuid().ToString("N"), SeedMode = "Once"
        };
        var db = new MongoContext(config);
        Task Start() => SeedService.RunAsync(db, config, NullLogger.Instance,
            _factory.Services.GetRequiredService<IWebHostEnvironment>());
        try
        {
            // Let site photos through, then interrupt the batch at the first event photo.
            await db.Database.RunCommandAsync<BsonDocument>(new BsonDocument
            {
                { "create", "gallery" }, { "validator", new BsonDocument("RefType", "site") }
            });
            await Assert.ThrowsAsync<MongoBulkWriteException<BsonDocument>>(Start);
            var first = await db.Gallery.Find(_ => true).FirstAsync();
            await db.Database.RunCommandAsync<BsonDocument>(new BsonDocument
            {
                { "collMod", "gallery" }, { "validator", new BsonDocument() }
            });
            await Start();
            var photos = await db.Gallery.Find(_ => true).ToListAsync();
            Assert.Equal(49, photos.Count);
            Assert.Contains(photos, p => p.Id == first.Id);
            var sites = await db.Sites.Find(_ => true).ToListAsync();
            var events = await db.Events.Find(_ => true).ToListAsync();
            foreach (var photo in photos)
            {
                if (photo.RefType == "site") Assert.Contains(sites, s => s.Id == photo.RefId);
                else Assert.Contains(events, e => e.Id == photo.RefId && e.EndDate < DateTime.UtcNow);
            }
            await db.Gallery.UpdateOneAsync(p => p.Id == first.Id,
                Builders<GalleryItem>.Update.Set(p => p.Caption, "Edited after recovery"));
            await db.AboutPages.UpdateOneAsync(p => p.Slug == "team",
                Builders<AboutPage>.Update.Set(p => p.HeroImage, "/images/about/team.jpg").Set(p => p.Title, "Edited team"));
            await db.AboutPages.UpdateOneAsync(p => p.Slug == "supporters",
                Builders<AboutPage>.Update.Set(p => p.HeroImage, "https://storage.example.test/images/custom.webp"));
            await Start();
            var team = await db.AboutPages.Find(p => p.Slug == "team").SingleAsync();
            Assert.Equal("Edited team", team.Title);
            Assert.Equal("/images/events/petra-by-night.jpg", team.HeroImage);
            Assert.Equal("https://storage.example.test/images/custom.webp", (await db.AboutPages.Find(p => p.Slug == "supporters").SingleAsync()).HeroImage);
            Assert.Equal("Edited after recovery", (await db.Gallery.Find(p => p.Id == first.Id).SingleAsync()).Caption);
        }
        finally
        {
            await db.Database.Client.DropDatabaseAsync(config.Database);
        }
    }

    [Theory]
    [InlineData("site")]
    [InlineData("event")]
    public async Task RelatedPhotographs_Filter_ReturnsMatchingLinksOnly(string kind)
    {
        var photo = await _db.Gallery.Find(g => g.RefType == kind && g.RefId != null).FirstAsync();
        var expected = await _db.Gallery.Find(g => g.RefType == kind && g.RefId == photo.RefId).ToListAsync();
        using var response = Json(await _client.GetStringAsync($"/api/v1/gallery/related?refType={kind}&refId={photo.RefId}"));
        var actual = response.RootElement.EnumerateArray().ToList();
        Assert.Equal(expected.Select(g => (g.Id, g.Caption)), actual.Select(g =>
            (g.GetProperty("id").GetString()!, g.GetProperty("caption").GetString()!)));
        Assert.Equal(expected.Select(g => g.ImageUrl), actual.Select(g => g.GetProperty("imageUrl").GetString()));
        Assert.All(actual, g => Assert.Equal(3, g.EnumerateObject().Count()));
    }

    [Fact]
    public async Task GetEvent_LinkedSite_ResolvesVenue()
    {
        var item = await _db.Events.Find(e => e.SiteId != null).FirstAsync();
        var site = await _db.Sites.Find(s => s.Id == item.SiteId).SingleAsync();
        using var response = Json(await _client.GetStringAsync("/api/v1/events/" + item.Slug));
        var summary = response.RootElement.GetProperty("site");
        Assert.Equal(site.Name, summary.GetProperty("name").GetString());
        Assert.Equal(site.Slug, summary.GetProperty("slug").GetString());
        Assert.Equal(site.Location, summary.GetProperty("location").GetString());
        Assert.Equal(site.Images, summary.GetProperty("images").EnumerateArray().Select(image => image.GetString()));
        Assert.Equal(4, summary.EnumerateObject().Count());
    }

    [Fact]
    public async Task Search_NoResults_ReturnsEmptySet()
    {
        var json = await _client.GetStringAsync("/api/v1/sites?q=qqqqzzzz");
        Assert.Contains("\"total\":0", json);
    }

    [Theory]
    [InlineData("[")]
    [InlineData(".*")]
    public async Task Search_RegexSyntax_TreatsInputAsLiteral(string query)
    {
        var response = await _client.GetAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"total\":0", await response.BodyAsync());
    }

    [Fact]
    public async Task Search_Category_FiltersSites()
    {
        var json = await _client.GetStringAsync("/api/v1/sites?category=Temples");
        Assert.Contains("Angkor Wat", json);
        Assert.DoesNotContain("\"name\":\"Petra\"", json);
    }

    [Fact]
    public async Task ListEvents_TypeFilter_CoversAllFourTypes()
    {
        var all = Json(await _client.GetStringAsync("/api/v1/events?all=true"));
        var kinds = all.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("type").GetString()).Distinct().Order(StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "awareness", "cultural", "exhibition", "walk" }, kinds);

        var exhibitions = Json(await _client.GetStringAsync("/api/v1/events?all=true&type=exhibition"));
        var items = exhibitions.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.Equal("exhibition", item.GetProperty("type").GetString()));

        var rejected = await _client.GetAsync("/api/v1/events?all=true&type=bogus");
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    [Fact]
    public async Task SeedEvents_VenueTime_MatchesItinerary()
    {
        // Other tests add programmes whose slug starts with "test-"; the seeded ones are everything else.
        var events = await _db.Events.Find(Builders<Event>.Filter.Regex(e => e.Slug, "^(?!test-)")).ToListAsync();
        Assert.Equal(11, events.Count);

        static TimeSpan Clock(string step) => TimeSpan.Parse(System.Text.RegularExpressions.Regex.Match(step, @"^(\d{2}:\d{2})").Groups[1].Value);

        foreach (var ev in events)
        {
            Assert.True(VenueTimeZones.TryResolve(ev.TimeZone, out _), $"{ev.Slug}: unknown zone '{ev.TimeZone}'");
            var start = VenueTimeZones.Local(ev.StartDate, ev.TimeZone);
            var end = VenueTimeZones.Local(ev.EndDate, ev.TimeZone);
            Assert.NotEmpty(ev.Itinerary);
            Assert.Equal(start.Date, end.Date);

            var leadUp = start.TimeOfDay - Clock(ev.Itinerary[0]);
            Assert.True(leadUp >= TimeSpan.Zero && leadUp <= TimeSpan.FromHours(1),
                $"{ev.Slug}: starts {start:HH:mm} but the itinerary meets at {ev.Itinerary[0][..5]}");

            var lastStep = Clock(ev.Itinerary[^1]);
            Assert.True(lastStep <= end.TimeOfDay, $"{ev.Slug}: itinerary runs to {lastStep} after the end at {end:HH:mm}");
        }
    }

    [Fact]
    public async Task AboutUs_Navigation_ListsSixSections()
    {
        var pages = Json(await _client.GetStringAsync("/api/v1/about")).RootElement.EnumerateArray().ToList();
        Assert.Equal(
            new[] { "What we do", "Our mission", "Our team", "Our achievements", "Our supporters", "Read About us" },
            pages.Select(page => page.GetProperty("title").GetString()).ToList());
        Assert.All(pages, page => Assert.False(string.IsNullOrWhiteSpace(page.GetProperty("content").GetString())));
    }

    [Fact]
    public async Task GetSite_AllSites_IncludesRequiredFieldsAndImages()
    {
        var sites = Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50")).RootElement.GetProperty("items");
        var seeded = sites.EnumerateArray().Where(site => !site.GetProperty("slug").GetString()!.StartsWith("test-")).ToList();
        Assert.True(seeded.Count > 0);
        foreach (var site in sites.EnumerateArray())
        {
            var slug = site.GetProperty("slug").GetString()!;
            foreach (var field in new[] { "name", "location", "historicalBackground", "architectureSignificance" })
                Assert.False(string.IsNullOrWhiteSpace(site.GetProperty(field).GetString()), $"{slug}: {field}");
        }
        Assert.All(seeded, site => Assert.True(site.GetProperty("images").GetArrayLength() > 0, $"{site.GetProperty("slug").GetString()} has no image"));
    }
}
