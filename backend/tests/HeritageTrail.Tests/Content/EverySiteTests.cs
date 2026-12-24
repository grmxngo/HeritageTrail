using System.Net;
using System.Text.Json;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>What the brief asks of a heritage site, checked on every published guide.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class EverySiteTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private async Task<JsonElement> GetAsync(string path)
    {
        using var visitor = _factory.NewPeer();
        return Json(await visitor.GetStringAsync(path)).RootElement;
    }

    private async Task<List<string>> SearchAsync(string query) =>
        (await GetAsync("/api/v1/sites?pageSize=50&" + query)).GetProperty("items").EnumerateArray()
            .Select(site => TestData.Text(site, "slug")).ToList();

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Guide_RequiredChapters_AreAllWritten(string slug)
    {
        var site = await GetAsync("/api/v1/sites/" + slug);
        foreach (var chapter in new[] { "name", "location", "category", "historicalBackground", "architectureSignificance", "culturalBackground" })
            Assert.False(string.IsNullOrWhiteSpace(TestData.Text(site, chapter)), chapter);
        // A paragraph, not a placeholder.
        Assert.True(TestData.Text(site, "historicalBackground").Length > 200);
        Assert.True(TestData.Text(site, "architectureSignificance").Length > 200);
        Assert.NotEmpty(site.GetProperty("facts").EnumerateArray());
        Assert.NotEmpty(site.GetProperty("timeline").EnumerateArray());
        Assert.All(site.GetProperty("timeline").EnumerateArray(), row =>
            Assert.True(TestData.Text(row, "year").Trim().Length > 0 && TestData.Text(row, "text").Trim().Length > 0));
        Assert.False(site.TryGetProperty("searchText", out _));
        Assert.False(site.TryGetProperty("categoryId", out _));
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Guide_Photographs_AreUniqueVerifiedAndIncludeTheCover(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        Assert.NotEmpty(site.Images);
        Assert.Equal(site.Images.Count, site.Images.Distinct().Count());
        Assert.Contains(site.CoverImage!, site.Images);
        var media = _factory.Services.GetRequiredService<PublicationMedia>();
        foreach (var image in site.Images) Assert.True(await media.AvailableAsync(image), image);
        foreach (var film in new[] { site.Video, site.ExplainerVideo }.OfType<string>())
            Assert.True(await media.AvailableAsync(film, MediaUse.Film), film);
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Guide_MapPosition_IsOnEarthAndNotTheOrigin(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        Assert.InRange(site.Lat!.Value, -90, 90);
        Assert.InRange(site.Lon!.Value, -180, 180);
        Assert.True(Math.Abs(site.Lat.Value) + Math.Abs(site.Lon.Value) > 1);
        Assert.False(await _db.Sites.Find(s => s.Slug != slug && s.Lat == site.Lat && s.Lon == site.Lon).AnyAsync());
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Search_NameInAnySpelling_FindsTheGuide(string slug)
    {
        var name = (await _db.Sites.Find(s => s.Slug == slug).SingleAsync()).Name;
        foreach (var typed in new[] { name, name.ToUpperInvariant(), SiteSearch.Fold(name), "  " + name + "  " })
            Assert.Contains(slug, await SearchAsync("q=" + Uri.EscapeDataString(typed)));
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Search_Country_FindsTheGuideAndOnlyThatCountry(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        var country = SiteSearch.Countries[site.CountryCode!];
        foreach (var typed in new[] { country.TwoLetterISORegionName, country.ThreeLetterISORegionName, country.EnglishName })
        {
            var found = await SearchAsync("q=" + Uri.EscapeDataString(typed));
            var there = (await _db.Sites.Find(s => s.CountryCode == site.CountryCode).ToListAsync()).Select(s => s.Slug).ToList();
            Assert.Contains(slug, found);
            Assert.Empty(there.Except(found));
            // A short code is also the start of words: "it" finds Italy and Itsukushima.
            foreach (var other in found.Except(there))
            {
                var words = (await _db.Sites.Find(s => s.Slug == other).SingleAsync()).SearchText!.Split(' ', '\n', '-', '\'', '(');
                Assert.True(typed.Length <= 3 && words.Any(w => w.StartsWith(SiteSearch.Fold(typed), StringComparison.Ordinal)), other);
            }
        }
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Filter_CategoryAndSection_ShowTheGuideInExactlyOneSection(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        var category = "category=" + Uri.EscapeDataString(site.Category);
        Assert.Contains(slug, await SearchAsync(category));
        Assert.Equal(site.IsAssociated, (await SearchAsync(category + "&associated=true")).Contains(slug));
        Assert.Equal(!site.IsAssociated, (await SearchAsync(category + "&associated=false")).Contains(slug));
        var other = await _db.Categories.Find(c => c.Name != site.Category).FirstAsync();
        Assert.DoesNotContain(slug, await SearchAsync("category=" + Uri.EscapeDataString(other.Name)));
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task GuidePage_RelatedPlaces_ShareTheCategoryAndExcludeThePage(string slug)
    {
        var guide = await GetAsync($"/api/v1/sites/{slug}?guide=true");
        var category = TestData.Text(guide.GetProperty("site"), "category");
        var related = guide.GetProperty("related").EnumerateArray().ToList();
        Assert.InRange(related.Count, 1, 3);
        Assert.All(related, place => Assert.Equal(category, TestData.Text(place, "category")));
        Assert.DoesNotContain(slug, related.Select(place => TestData.Text(place, "slug")));
        Assert.Equal(related.Count, related.Select(place => TestData.Text(place, "slug")).Distinct().Count());
        var id = TestData.Text(guide.GetProperty("site"), "id");
        Assert.All(guide.GetProperty("events").EnumerateArray(), walk => Assert.Equal(id, TestData.Text(walk, "siteId")));
        Assert.Equal((await GetAsync($"/api/v1/sites/{slug}/events")).GetArrayLength(), guide.GetProperty("events").GetArrayLength());
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task EditForm_OpenedAndSavedUnchanged_KeepsEveryPublishedField(string slug)
    {
        var before = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        var html = await (await _factory.AdminAsync()).GetStringAsync($"/admin/sites/{before.Id}/edit");
        Assert.Contains($"value=\"{before.Slug}\"", html);

        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<AdminSitesService>().SaveAsync(SiteInput.FromSite(before));
        Assert.True(result.Outcome == Outcome.Success, result.Message);
        var after = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        Assert.Equal(before.Revision + 1, after.Revision);
        after.Revision = before.Revision;
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
    }

    [Theory]
    [MemberData(nameof(TestData.SiteSlugs), MemberType = typeof(TestData))]
    public async Task Invitation_SentByAMember_NamesThePlaceAndLinksToItsPage(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).SingleAsync();
        // A new member each time: the daily limit is covered by InvitationTests.
        var member = Guid.NewGuid().ToString("N")[..24];
        var friend = UniqueEmail("friend");
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<InvitationService>()
            .Invite(slug, new(friend, member, Guid.NewGuid()), member, "Lan");
        Assert.Equal(Outcome.Success, result.Outcome);
        var mail = Assert.Single(_factory.Mail.Messages, m => m.To == friend);
        Assert.Equal($"Lan invites you to explore {site.Name}", mail.Subject);
        Assert.Contains($"http://127.0.0.1:3200/sites/{slug}\n", mail.Body);
        Assert.Contains(site.Location, mail.Body);
        await _db.Invitations.DeleteManyAsync(i => i.FromUserId == member);
    }

    [Theory]
    [MemberData(nameof(TestData.Categories), MemberType = typeof(TestData))]
    public async Task Category_FromTheBrief_HasGuidesAndCannotBeDeleted(string name)
    {
        Assert.NotEmpty(await SearchAsync("category=" + name));
        using var scope = _factory.Services.CreateScope();
        var category = await _db.Categories.Find(c => c.Name == name).SingleAsync();
        var result = await scope.ServiceProvider.GetRequiredService<AdminCategoriesService>().DeleteAsync(category.Id);
        Assert.Equal(Outcome.Invalid, result.Outcome);
        Assert.True(await _db.Categories.Find(c => c.Name == name).AnyAsync());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(20)]
    [InlineData(50)]
    public async Task Paging_AnyPageSize_ShowsEveryGuideOnce(int size)
    {
        var total = (int)await _db.Sites.CountDocumentsAsync(_ => true);
        var seen = new List<string>();
        for (var page = 1; page <= (total + size - 1) / size; page++)
        {
            var items = (await GetAsync($"/api/v1/sites?page={page}&pageSize={size}")).GetProperty("items").EnumerateArray().ToList();
            Assert.InRange(items.Count, 1, size);
            seen.AddRange(items.Select(site => TestData.Text(site, "slug")));
        }
        Assert.Equal(total, seen.Count);
        Assert.Equal(total, seen.Distinct().Count());
        Assert.Empty((await GetAsync($"/api/v1/sites?page={total + 1}&pageSize={size}")).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("/api/v1/sites/atlantis")]
    [InlineData("/api/v1/sites/atlantis?guide=true")]
    [InlineData("/api/v1/sites/atlantis/events")]
    [InlineData("/api/v1/sites/PETRA")]
    [InlineData("/api/v1/sites/..%2Fadmin")]
    [InlineData("/api/v1/events/none")]
    [InlineData("/api/v1/events/none/interest")]
    [InlineData("/api/v1/about/none")]
    [InlineData("/api/v1/nothing")]
    public async Task UnknownAddress_Api_IsNotFound(string path)
    {
        using var visitor = _factory.NewPeer();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync(path)).StatusCode);
    }
}
