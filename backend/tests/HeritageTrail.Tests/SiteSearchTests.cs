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
    [InlineData("ma", "bagan,machu-picchu,petra,sigiriya,taj-mahal")]
    [InlineData("mac", "machu-picchu")]
    [InlineData("mach", "machu-picchu")]
    [InlineData("gi", "giza")]
    [InlineData("petra jordan", "petra")]
    [InlineData("jordan, petra", "petra")]
    [InlineData("angkor wat cambodia", "angkor-wat")]
    [InlineData("great wall china", "great-wall")]
    [InlineData("taj-mahal", "taj-mahal")]
    [InlineData("chichen itza", "chichen-itza")]
    [InlineData("palace in vienna", "schonbrunn-palace")]
    [InlineData("petra cambodia", "")]
    [InlineData("-", "")]
    [InlineData("Oman", "")]
    [InlineData("temple", "abu-simbel,angkor-wat,bagan,borobudur,itsukushima-shrine,kinkaku-ji")]
    [InlineData(".*", "")]
    [InlineData("\u0301", "")]
    [InlineData("castles", "himeji-castle")]
    [InlineData("fortress", "amber-fort,great-wall,himeji-castle,red-fort,sigiriya,tower-of-london")]
    [InlineData("japanese castle", "himeji-castle")]
    [InlineData("egyptian temple", "abu-simbel")]
    [InlineData("Vietnamese", "hue-imperial-city")]
    [InlineData("forts", "amber-fort,great-wall,himeji-castle,red-fort,sigiriya,tower-of-london")]
    [InlineData("Africa", "abu-simbel,giza")]
    [InlineData("south america", "machu-picchu,rapa-nui")]
    [InlineData("oceania", "")]
    [InlineData("Huế, Việt Nam", "hue-imperial-city")]
    [InlineData("Istanbul, Turkey", "hagia-sophia,topkapi-palace")]
    [InlineData("Hagia Sophia Turkey", "hagia-sophia")]
    [InlineData("temples in Asia", "angkor-wat,bagan,borobudur,itsukushima-shrine,kinkaku-ji")]
    [InlineData("temples in Africa", "abu-simbel")]
    [InlineData("the Great Wall of China", "great-wall")]
    public async Task Search_CountryOrText_ReturnsExactMatches(string query, string expected)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query)));
        var slugs = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Order();
        Assert.Equal(expected, string.Join(",", slugs));
    }

    [Fact]
    public async Task Search_TypeInAContinent_ListsThatTypeThere()
    {
        var museums = await _db.Sites.Find(s => s.Category == "Museums").ToListAsync();
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50&q=museums%20in%20Europe"));
        var found = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).ToList();
        Assert.Contains("british-museum", found);
        Assert.Contains("acropolis-museum", found);
        Assert.DoesNotContain("palace-of-versailles", found);
        Assert.All(museums.Where(s => s.CountryCode is "GB" or "GR" or "FR" or "IT"), s => Assert.Contains(s.Slug, found));
    }

    [Theory]
    [InlineData("palace", "palace-of-versailles")] // The name starts with it. Other palaces follow.
    [InlineData("tower", "tower-of-london")]
    [InlineData("Red Fort", "red-fort")]
    [InlineData("hue", "hue-imperial-city")]
    public async Task Search_BestMatchComesFirst(string query, string expected)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query)));
        Assert.Equal(expected, json.RootElement.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    [Fact]
    public void Rank_OrdersNameBeforePlaceCountryAndCategory()
    {
        int Rank(string name, string location, string category) => SiteSearch.Rank("Phú Fort", name, location, category);
        int[] ranks = [Rank("Phu Fort", "", ""), Rank("Phu Fort Gate", "", ""), Rank("Old Fort of Phu", "", ""), Rank("Old Fort", "Phú", ""),
            Rank("Old Gate", "", "Temples"), Rank("Old Gate", "", "Forts")];
        Assert.Equal([0, 1, 2, 3, 4, 5], ranks);
    }

    [Fact]
    public async Task Search_PagesKeepTheOrderAndRepeatNothing()
    {
        async Task<List<string>> Read(string page) => SiteNames(Json(await _client.GetStringAsync("/api/v1/sites?q=a&" + page)));
        var all = await Read("pageSize=50");
        Assert.True(all.Count > 6);
        Assert.Equal(all.Take(6), (await Read("pageSize=3")).Concat(await Read("pageSize=3&page=2")));
    }

    [Theory]
    [InlineData("moai", "rapa-nui")]
    [InlineData("khmer", "angkor-wat")]
    [InlineData("parthenon", "acropolis-museum")]
    [InlineData("roman", "colosseum")]
    [InlineData("unesco", null)]
    public async Task Search_WordOnlyInTheGuide_StillFindsThePlace(string query, string? expected)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50&q=" + Uri.EscapeDataString(query)));
        var slugs = json.RootElement.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("slug").GetString()).ToList();
        Assert.NotEmpty(slugs);
        if (expected is not null) Assert.Contains(expected, slugs);
    }

    [Fact]
    public async Task Search_King_LeavesOutTheUnitedKingdom()
    {
        foreach (var place in new[] { "london, united kingdom", "kingdom of kings" })
        {
            var site = new HeritageSite { Name = "King test", Slug = "test-" + Guid.NewGuid().ToString("N"), SearchText = place };
            await _db.Sites.InsertOneAsync(site);
            try
            {
                var found = await _db.Sites.CountDocumentsAsync(Builders<HeritageSite>.Filter.Eq(s => s.Id, site.Id) & SiteSearch.Filter("king"));
                Assert.Equal(place.Contains("kings") ? 1 : 0, found);
            }
            finally { await _db.Sites.DeleteOneAsync(s => s.Id == site.Id); }
        }
    }

    [Fact]
    public void Rank_King_IgnoresTheKingdomInAnAddress() =>
        Assert.Equal(4, SiteSearch.Rank("king", "Tower", "London, United Kingdom", "Forts"));

    [Theory]
    [InlineData("temple walk", "temple-walk-angkor", "angkor-wat")]
    [InlineData("petra by night", "petra-by-night", "petra")]
    [InlineData("petra", null, "petra")]
    [InlineData("temple", null, null)]
    public async Task Search_NameOfAProgramme_LeadsToItAndItsPlace(string query, string? programme, string? place)
    {
        var page = Json(await _client.GetStringAsync("/api/v1/sites?directory=true&q=" + Uri.EscapeDataString(query))).RootElement;
        Assert.Equal(programme, page.GetProperty("programmes").EnumerateArray().Select(e => e.GetProperty("slug").GetString()).SingleOrDefault());
        if (place is not null) Assert.Equal(place, page.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("slug").GetString()).Single());
    }

    [Theory]
    [InlineData("ingdom")] // "king" must not find the United Kingdom either, but guides do speak of kings.
    [InlineData("ondon")]
    public async Task Search_InsideAWord_FindsNothing(string query) =>
        Assert.Empty(SiteNames(Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50&q=" + query))));

    [Fact]
    public async Task RenamedCategory_OldNameStillFindsTheSites()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<AdminCategoriesService>();
        var category = await _db.Categories.Find(c => c.Name == "Temples").SingleAsync();
        async Task<List<string>> Read(string query) => SiteNames(Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50&" + query)));
        var before = await Read("category=Temples");
        Assert.NotEmpty(before);
        try
        {
            Assert.Equal(Outcome.Success, (await service.RenameAsync(category.Id, "Temples", "Holy places")).Outcome);
            Assert.Equal(before, await Read("category=Temples"));
            Assert.Equal(before.Order(), (await Read("q=temple")).Order());
            var page = Json(await _client.GetStringAsync("/api/v1/sites?directory=true&category=Temples")).RootElement;
            Assert.Equal("Holy places", page.GetProperty("category").GetString());
        }
        finally
        {
            await service.RenameAsync(category.Id, "Holy places", "Temples");
            await _db.Categories.UpdateOneAsync(c => c.Id == category.Id, Builders<Category>.Update.Set(c => c.FormerNames, []));
        }
    }

    [Theory]
    [InlineData("pertra", "petra")]
    [InlineData("Machupichu", "machu-picchu")]
    [InlineData("tajmahal", "taj-mahal")]
    [InlineData("colloseum", "colosseum")]
    [InlineData("angkor watt", "angkor-wat")]
    [InlineData("stonehege", "stonehenge")]
    [InlineData("hagia sofia turkey", "hagia-sophia")]
    [InlineData("qqqqqqqq", "")]
    [InlineData("zz", "")]
    [InlineData("-", "")]
    public async Task Search_TypingMistake_OffersTheClosestName(string query, string expected)
    {
        using var json = Json(await _client.GetStringAsync("/api/v1/sites?directory=true&q=" + Uri.EscapeDataString(query)));
        Assert.Equal(0, json.RootElement.GetProperty("total").GetInt32());
        var offered = json.RootElement.GetProperty("suggestions").EnumerateArray().Select(s => s.GetProperty("slug").GetString()).ToList();
        Assert.Equal(expected, offered.FirstOrDefault() ?? "");
        Assert.True(offered.Count <= 3);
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
