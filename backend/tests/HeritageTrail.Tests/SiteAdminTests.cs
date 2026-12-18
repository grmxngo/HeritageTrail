using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class SiteAdminTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Admin_AddsSite_AppearsOnPublicList()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");
        var resp = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["name"] = "Test Tower",
            ["slug"] = "test-tower",
            ["category"] = "Temples",
            ["location"] = "Test City",
            ["historicalBackground"] = "Built for the test suite.",
            ["architectureSignificance"] = "Its arches are load-bearing.",
            ["culturalBackground"] = "Holds one ceremony a year.",
            ["imagesCsv"] = "",
            ["factsText"] = "Fact one\nFact two",
            ["isAssociated"] = "false"
        }));
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);

        var list = await _client.GetStringAsync("/api/v1/sites?pageSize=50");
        Assert.Contains("Test Tower", list);
    }

    [Fact]
    public async Task Admin_DeletesCategoryInUse_IsBlocked()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var categories = await _db.Categories.Find(c => c.Name == "Temples").FirstOrDefaultAsync();
        Assert.NotNull(categories);

        var token = await Http.TokenAsync(_client, "/admin/categories");
        await _client.PostAsync($"/admin/categories/{categories.Id}/delete",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            }));

        var page = await _client.GetStringAsync("/admin/categories");
        Assert.Contains("Cannot delete", page);
        Assert.Contains("Temples", page);
    }

    [Fact]
    public async Task Admin_SiteWithTakenAddress_IsRefusedWithAMessage()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");

        // "alhambra" belongs to a seeded site.
        var resp = await _client.PostAsync("/admin/sites",
            new FormUrlEncodedContent(SiteForm(token, "Second Alhambra", "alhambra", "Granada, Spain")));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var form = await resp.BodyAsync();
        Assert.Contains("already exists", form);
        Assert.Contains("value=\"Second Alhambra\"", form);
        Assert.Equal(before, await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty));
    }

    [Fact]
    public async Task MissingLocationKeepsName()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");

        var resp = await _client.PostAsync("/admin/sites",
            new FormUrlEncodedContent(SiteForm(token, "Nameless Place Test", "nameless-place-test", "")));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var form = await resp.BodyAsync();
        Assert.Contains("Location is required", form);
        Assert.Contains("value=\"Nameless Place Test\"", form);
        Assert.Equal(before, await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty));
    }

    [Fact]
    public async Task Admin_UploadsSitePhotograph_ItIsAttachedToTheSite()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");

        using var content = new MultipartFormDataContent();
        foreach (var (field, value) in SiteForm(token, "Photo Tower Test", "photo-tower-test", "Test City"))
            content.Add(new StringContent(value), field);
        content.Add(new ByteArrayContent(PixelPng), "Input.Photos", "pixel.png");

        var resp = await _client.PostAsync("/admin/sites", content);

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        var site = await _db.Sites.Find(s => s.Slug == "photo-tower-test").FirstOrDefaultAsync();
        Assert.NotNull(site);
        var image = Assert.Single(site.Images);
        Assert.StartsWith(TestAssetStore.BaseUrl, image);
        Assert.EndsWith(".webp", image);
    }

    [Fact]
    public async Task Admin_DuplicateCategory_IsRefused()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/categories");

        var resp = await _client.PostAsync("/admin/categories", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["name"] = "Temples"
        }));

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("already exists", await _client.GetStringAsync("/admin/categories"));
        Assert.Equal(1, await _db.Categories.CountDocumentsAsync(c => c.Name == "Temples"));
    }

    [Fact]
    public async Task AssociatedLocationHasSeparateListing()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);

        // The form for a new location opens with the associated flag already switched on.
        var form = await _client.GetStringAsync("/admin/locations/new");
        Assert.Contains("Other heritage location", form);

        var token = await Http.TokenAsync(_client, "/admin/locations/new");
        var save = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["name"] = "Test Associated Mill",
            ["slug"] = "test-associated-mill",
            ["category"] = "Monuments",
            ["location"] = "Test Village",
            ["historicalBackground"] = "A mill tied to the organisation.",
            ["architectureSignificance"] = "Timber framing.",
            ["isAssociated"] = "true"
        }));
        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        Assert.Equal("/admin/locations", save.Headers.Location?.ToString());

        // The locations list the admin returns to shows the new row.
        var locationsPage = await _client.GetStringAsync("/admin/locations");
        Assert.Contains("Test Associated Mill", locationsPage);

        var associated = Json(await _client.GetStringAsync("/api/v1/sites?associated=true&pageSize=50"));
        var others = Json(await _client.GetStringAsync("/api/v1/sites?associated=false&pageSize=50"));
        Assert.Contains("Test Associated Mill", SiteNames(associated));
        Assert.DoesNotContain("Test Associated Mill", SiteNames(others));
    }

    [Fact]
    public async Task Admin_SiteWithUnsafeImageUrl_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");
        var slug = $"unsafe-img-{Guid.NewGuid():N}";
        var resp = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.Name"] = "Unsafe Image Probe",
            ["Input.Slug"] = slug,
            ["Input.Category"] = "Temples",
            ["Input.Location"] = "Test City",
            ["Input.HistoricalBackground"] = "History",
            ["Input.ArchitectureSignificance"] = "Significance",
            ["Input.ImagesCsv"] = "javascript:alert(1)"
        }));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(0, await _db.Sites.CountDocumentsAsync(s => s.Slug == slug));
    }

    [Fact]
    public async Task Admin_DeletesSiteInUse_IsBlocked()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var site = await _db.Sites.Find(s => s.Slug == "angkor-wat").FirstOrDefaultAsync();
        Assert.NotNull(site);

        var token = await Http.TokenAsync(_client, "/admin/sites");
        await _client.PostAsync($"/admin/sites/{site.Id}/delete",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            }));

        Assert.NotNull(await _db.Sites.Find(s => s.Id == site.Id).FirstOrDefaultAsync());
        var page = await _client.GetStringAsync("/admin/sites");
        Assert.Contains("Cannot delete", page);
        Assert.Contains(site.Name, page);
    }

    [Fact]
    public async Task Admin_AssociatedLocationEdit_HighlightsLocationsSection()
    {
        var location = await _db.Sites.Find(s => s.IsAssociated).FirstOrDefaultAsync();
        Assert.NotNull(location);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync($"/admin/sites/{location.Id}/edit");
        Assert.Contains("<title>Edit location", html);
        Assert.Matches("<a class=\"on\" href=\"/admin/locations\"", html);
    }

    [Theory]
    [InlineData("sites", false)]
    [InlineData("locations", true)]
    public async Task NewFormSelectsTheRightKind(string section, bool associated)
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync($"/admin/{section}/new");
        var checkbox = Assert.Single(html.Split('<'), tag =>
            tag.StartsWith("input ") && tag.Contains("type=\"checkbox\"") && tag.Contains("name=\"Input.IsAssociated\""));
        Assert.Equal(associated, checkbox.Split('>')[0].Contains("checked="));
        Assert.Contains("name=\"Input.Category\"", html);
        Assert.Contains("Temples", html);
    }
}
