using System.Text.Json;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class DirectoryReadTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task ListSites_Directory_ReturnsFilteredPageAndAllCategories()
    {
        const string search = "/api/v1/sites?q=UK&pageSize=1&page=2";
        using var list = Json(await _client.GetStringAsync(search));
        using var categories = Json(await _client.GetStringAsync("/api/v1/categories"));
        using var directory = Json(await _client.GetStringAsync(search + "&directory=true"));
        Assert.False(list.RootElement.TryGetProperty("categories", out _));
        foreach (var key in new[] { "items", "page", "pageSize", "total" })
            Assert.True(JsonElement.DeepEquals(list.RootElement.GetProperty(key), directory.RootElement.GetProperty(key)));
        Assert.True(JsonElement.DeepEquals(categories.RootElement, directory.RootElement.GetProperty("categories")));
    }

    [Fact]
    public async Task GetSite_Guide_IncludesEventsAndThreeRelatedSites()
    {
        const string path = "/api/v1/sites/angkor-wat";
        using var original = Json(await _client.GetStringAsync(path));
        using var walks = Json(await _client.GetStringAsync(path + "/events"));
        using var guide = Json(await _client.GetStringAsync(path + "?guide=true"));
        Assert.True(JsonElement.DeepEquals(original.RootElement, guide.RootElement.GetProperty("site")));
        Assert.True(JsonElement.DeepEquals(walks.RootElement, guide.RootElement.GetProperty("events")));

        var category = Uri.EscapeDataString(original.RootElement.GetProperty("category").GetString()!);
        using var sites = Json(await _client.GetStringAsync("/api/v1/sites?pageSize=50&category=" + category));
        var peers = sites.RootElement.GetProperty("items").EnumerateArray().ToArray();
        var last = peers[^1].GetProperty("slug").GetString();
        using var final = Json(await _client.GetStringAsync($"/api/v1/sites/{last}?guide=true"));
        var cards = final.RootElement.GetProperty("related").EnumerateArray().ToArray();
        Assert.Equal(3, cards.Length);
        for (var i = 0; i < cards.Length; i++)
        {
            Assert.False(cards[i].TryGetProperty("historicalBackground", out _));
            foreach (var field in new[] { "id", "slug", "name", "location", "category", "isAssociated", "images", "coverImage" })
                Assert.True(JsonElement.DeepEquals(peers[i].GetProperty(field), cards[i].GetProperty(field)));
        }
    }
}
