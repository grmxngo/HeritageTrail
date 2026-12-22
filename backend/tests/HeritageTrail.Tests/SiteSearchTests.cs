using System.Net;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class SiteSearchTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData(" UK ", "british-museum,stonehenge,tower-of-london")]
    [InlineData("U.K.", "british-museum,stonehenge,tower-of-london")]
    [InlineData("United   Kingdom", "british-museum,stonehenge,tower-of-london")]
    [InlineData("England", "british-museum,stonehenge,tower-of-london")]
    [InlineData("GBR", "british-museum,stonehenge,tower-of-london")]
    [InlineData("GB", "british-museum,stonehenge,tower-of-london")]
    [InlineData("Türkiye", "ephesus,hagia-sophia,topkapi-palace")]
    [InlineData("Turkey", "ephesus,hagia-sophia,topkapi-palace")]
    [InlineData("Topkapi", "topkapi-palace")]
    [InlineData("SchOnbrUnn", "schonbrunn-palace")]
    [InlineData("Hue", "hue-imperial-city")]
    [InlineData("Hue\u0302\u0301", "hue-imperial-city")]
    [InlineData("China", "forbidden-city,great-wall")]
    [InlineData("US", "")]
    [InlineData("temple", "abu-simbel,angkor-wat,bagan,borobudur,itsukushima-shrine,kinkaku-ji")]
    [InlineData(".*", "")]
    [InlineData("\u0301", "")]
    public async Task Search_CountryOrText_ReturnsExactMatches(string query, string expected)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query)));
        var slugs = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Order();
        Assert.Equal(expected, string.Join(",", slugs));
    }

    [Theory]
    [InlineData("Bosnia and Herzegovina", "BA")]
    [InlineData("São Tomé and Príncipe", "ST")]
    [InlineData("Antigua and Barbuda", "AG")]
    [InlineData("Trinidad and Tobago", "TT")]
    [InlineData("Saint Lucia", "LC")]
    [InlineData("Saint Kitts and Nevis", "KN")]
    [InlineData("Saint Vincent and the Grenadines", "VC")]
    [InlineData("Republic of the Congo", "CG")]
    [InlineData("Democratic Republic of the Congo", "CD")]
    [InlineData("Palestine", "PS")]
    public void Country_UsualName_IsRecognised(string name, string code) =>
        Assert.Equal(code, SiteSearch.Country(SiteSearch.Fold(name)));

    [Theory]
    [InlineData("q=UK&category=Forts", 1, "tower-of-london")]
    [InlineData("q=TR&associated=true", 1, "topkapi-palace")]
    [InlineData("q=Turkey&associated=false", 2, "ephesus")]
    [InlineData("q=GB&page=2&pageSize=1", 3, "stonehenge")]
    public async Task Search_CountryFilter_AppliesBeforeCountAndPagination(string filters, int total, string first)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?" + filters));
        Assert.Equal(total, json.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(first, json.RootElement.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    [Fact]
    public async Task EditSite_CountryChange_UpdatesSearchAndRejectsInvalidEdits()
    {
        var place = new HeritageSite
        {
            Slug = Guid.NewGuid().ToString("N"), Name = "Selçuk Lodge", Location = "Selçuk",
            Category = "Temples", CountryCode = "TR", Images = ["/images/sites/petra/img0.jpg"],
            CulturalBackground = "Music", HistoricalBackground = "History", ArchitectureSignificance = "Arches"
        };
        using var scope = _factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminSitesService>();
        async Task<bool> Matches(string q)
        {
            using var page = Json(await _client.GetStringAsync("/api/v1/sites?q=" + Uri.EscapeDataString(q)));
            return page.RootElement.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetString() == place.Id);
        }
        try
        {
            await _db.Sites.InsertOneAsync(place);
            var draft = SiteInput.FromSite(place);
            foreach (var country in new string?[] { null, "ZZ", "GBR", "GB\n" })
            {
                draft.CountryCode = country;
                Assert.Equal(Outcome.Invalid, (await admin.SaveAsync(draft)).Outcome);
            }
            draft.CountryCode = "TR";
            Assert.Equal(Outcome.Success, (await admin.SaveAsync(draft)).Outcome);
            Assert.True(await Matches("Selcuk"));
            Assert.True(await Matches("Turkey"));
            Assert.False(await Matches("UK"));
            var change = SiteInput.FromSite((await admin.FindAsync(place.Id))!);
            change.Name = "King’s House";
            change.Location = "Cardiff";
            change.CountryCode = "GB";
            change.Region = "Wales";
            Assert.Equal(Outcome.Success, (await admin.SaveAsync(change)).Outcome);
            Assert.Equal(Outcome.Conflict, (await admin.SaveAsync(draft)).Outcome);
            Assert.True(await Matches("King's House"));
            Assert.True(await Matches("Wales"));
            Assert.True(await Matches("UK"));
            Assert.False(await Matches("England"));
            Assert.False(await Matches("Selcuk"));
            Assert.False(await Matches("TR"));
            var json = await _client.GetStringAsync("/api/v1/sites/" + place.Slug);
            Assert.DoesNotContain("searchText", json);
            Assert.Equal("King’s House", Json(json).RootElement.GetProperty("name").GetString());
        }
        finally { await _db.Sites.DeleteOneAsync(s => s.Id == place.Id); }
    }

    [Fact]
    public async Task UpgradeSearch_SeedingDisabled_PreservesCustomLocationsAndAdvancesOnce()
    {
        var config = _factory.Services.GetRequiredService<EnvironmentConfig>() with
        {
            Database = "heritagetrail_test_upgrade_" + Guid.NewGuid().ToString("N"), SeedMode = "None"
        };
        var db = new MongoContext(config);
        Task Start() => SeedService.RunAsync(db, config, NullLogger.Instance, _factory.Services.GetRequiredService<IWebHostEnvironment>());
        try
        {
            var unchanged = new HeritageSite { Name = "Edited title", Slug = "stonehenge", Location = "Wiltshire, England", Revision = 7 };
            var custom = new HeritageSite { Name = "Café", Slug = "british-museum", Location = "London, Ontario", Revision = 2 };
            await db.Sites.InsertManyAsync([unchanged, custom]);
            await Start();
            await Start();
            Assert.Equal(2, await db.Sites.CountDocumentsAsync(_ => true));
            var known = await db.Sites.Find(s => s.Id == unchanged.Id).SingleAsync();
            Assert.Equal(8, known.Revision);
            Assert.Equal("Edited title", known.Name);
            Assert.Equal("GB", known.CountryCode);
            Assert.Equal("England", known.Region);
            var legacy = await db.Sites.Find(s => s.Id == custom.Id).SingleAsync();
            Assert.Equal(3, legacy.Revision);
            Assert.Null(legacy.CountryCode);
            Assert.Null(legacy.Region);
            Assert.Equal("London, Ontario", legacy.Location);
            Assert.Equal(1, await db.Sites.CountDocumentsAsync(SiteSearch.Filter("UK")));
            Assert.Equal(1, await db.Sites.CountDocumentsAsync(SiteSearch.Filter("Cafe")));
        }
        finally { await db.Database.Client.DropDatabaseAsync(config.Database); }
    }

    [Fact]
    public async Task Search_NullByte_RejectsBeforeBuildingFilter()
    {
        var response = await _client.GetAsync("/api/v1/sites?q=%00abc");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
