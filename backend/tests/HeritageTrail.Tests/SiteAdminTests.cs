using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class SiteAdminTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task CreateSite_ValidForm_AppearsInPublicList()
    {
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, "/admin/sites/new");
            var resp = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["name"] = "Test Tower",
                ["slug"] = "test-tower",
                ["category"] = "Temples",
                ["countryCode"] = "GB",
                ["location"] = "Test City",
                ["historicalBackground"] = "Built for the test suite.",
                ["architectureSignificance"] = "Its arches are load-bearing.",
                ["culturalBackground"] = "Holds one ceremony a year.",
                ["imagesCsv"] = "/images/sites/petra/img0.jpg",
                ["factsText"] = "Fact one\nFact two",
                ["isAssociated"] = "false"
            }));
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);

            var list = await _client.GetStringAsync("/api/v1/sites?pageSize=50");
            Assert.Contains("Test Tower", list);
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == "test-tower"); }
    }

    [Fact]
    public async Task DeleteCategory_ReferencedBySite_BlocksDeletion()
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
    public async Task CreateSite_DuplicateSlug_ShowsError()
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
    public async Task CreateSite_NameOfADeletedSite_GetsTheNextFreeAddress()
    {
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            foreach (var address in new[] { "test-ruin", "test-ruin-2", "test-ruin-3" })
            {
                Assert.Equal(HttpStatusCode.Redirect, (await CreateRuin("")).StatusCode);
                var site = await _db.Sites.Find(s => s.Name == "Test Ruin").SingleAsync();
                Assert.Equal(address, site.Slug);
                var token = await Http.TokenAsync(_client, "/admin/sites/new");
                await _client.PostAsync($"/admin/sites/{site.Id}/delete", new FormUrlEncodedContent(new Dictionary<string, string>
                    { ["__RequestVerificationToken"] = token, ["revision"] = site.Version.ToString() }));
                Assert.False(await _db.Sites.Find(s => s.Id == site.Id).AnyAsync());
            }

            // An address the editor typed is never changed behind their back.
            Assert.Contains("This address was retired", await (await CreateRuin("test-ruin")).BodyAsync());
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Name == "Test Ruin"); }

        async Task<HttpResponseMessage> CreateRuin(string slug)
        {
            var token = await Http.TokenAsync(_client, "/admin/sites/new");
            using var content = new MultipartFormDataContent();
            foreach (var (field, value) in SiteForm(token, "Test Ruin", slug, "Test City"))
                content.Add(new StringContent(value), field);
            content.Add(new StringContent("The ruin from the road"), "Input.NewNotes[0].Description");
            content.Add(new StringContent("Test archive"), "Input.NewNotes[0].Credit");
            content.Add(new StringContent("Original image"), "Input.NewNotes[0].Source");
            content.Add(new ByteArrayContent(PixelPng), "Input.Photos", "pixel.png");
            return await _client.PostAsync("/admin/sites", content);
        }
    }

    [Fact]
    public async Task SaveSite_MissingLocation_PreservesName()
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
    public async Task UploadSitePhoto_ValidFile_AttachesImage()
    {
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, "/admin/sites/new");

            using var content = new MultipartFormDataContent();
            foreach (var (field, value) in SiteForm(token, "Photo Tower Test", "photo-tower-test", "Test City"))
                content.Add(new StringContent(value), field);
            content.Add(new StringContent("The tower entrance"), "Input.NewNotes[0].Description");
            content.Add(new StringContent("Test archive"), "Input.NewNotes[0].Credit");
            content.Add(new StringContent("Original image"), "Input.NewNotes[0].Source");
            content.Add(new ByteArrayContent(PixelPng), "Input.Photos", "pixel.png");

            var resp = await _client.PostAsync("/admin/sites", content);

            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            var site = await _db.Sites.Find(s => s.Slug == "photo-tower-test").FirstOrDefaultAsync();
            Assert.NotNull(site);
            var image = Assert.Single(site.Images);
            var note = Assert.Single(site.PhotoNotes);
            Assert.Equal(image, note.Url);
            Assert.Equal("The tower entrance", note.Description);
            Assert.StartsWith(TestAssetStore.UploadRoot, image);
            Assert.EndsWith(".webp", image);
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == "photo-tower-test"); }
    }

    [Theory]
    [InlineData("X", "50")]
    [InlineData("Source", "101")]
    public async Task UploadSitePhotos_InvalidNotes_RejectsWholeBatch(string source, string focus)
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");
        var before = _factory.Assets.Objects.Keys.Order().ToArray();
        var slug = "bad-batch-" + Guid.NewGuid().ToString("N")[..8];
        using var body = new MultipartFormDataContent();
        foreach (var (field, value) in SiteForm(token, "Unpublished", slug, "Test City"))
            body.Add(new StringContent(value), field);
        for (var i = 0; i < 2; i++)
        {
            body.Add(new ByteArrayContent(PixelPng), "Input.Photos", $"pixel{i}.png");
            body.Add(new StringContent($"Door {i}"), $"Input.NewNotes[{i}].Description");
            body.Add(new StringContent("Archive"), $"Input.NewNotes[{i}].Credit");
            body.Add(new StringContent(i == 0 ? "Test" : source), $"Input.NewNotes[{i}].Source");
            body.Add(new StringContent(i == 0 ? "50" : focus), $"Input.NewNotes[{i}].FocusX");
        }
        try
        {
            using var response = await _client.PostAsync("/admin/sites", body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Each upload needs", await response.BodyAsync());
            Assert.False(await _db.Sites.Find(s => s.Slug == slug).AnyAsync());
            Assert.Equal(before, _factory.Assets.Objects.Keys.Order());
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == slug); }
    }

    [Fact]
    public async Task CreateCategory_DuplicateName_RejectsRequest()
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
    public async Task ListSites_AssociatedLocation_UsesSeparateListing()
    {
        try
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
                ["countryCode"] = "GB",
                ["location"] = "Test Village",
                ["historicalBackground"] = "A mill tied to the organisation.",
                ["architectureSignificance"] = "Timber framing.",
                ["culturalBackground"] = "Local milling traditions.", ["imagesCsv"] = "/images/sites/petra/img0.jpg",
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
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == "test-associated-mill"); }
    }

    [Fact]
    public async Task SaveSite_UnsafeImageUrl_RejectsRequest()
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
            ["Input.CountryCode"] = "GB", ["Input.Location"] = "Test City",
            ["Input.HistoricalBackground"] = "History",
            ["Input.ArchitectureSignificance"] = "Significance",
            ["Input.ImagesCsv"] = "javascript:alert(1)"
        }));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(0, await _db.Sites.CountDocumentsAsync(s => s.Slug == slug));
    }

    [Fact]
    public async Task DeleteSite_LinkedEvents_BlocksDeletion()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var site = await _db.Sites.Find(s => s.Slug == "angkor-wat").FirstOrDefaultAsync();
        Assert.NotNull(site);

        var token = await Http.TokenAsync(_client, "/admin/sites");
        await _client.PostAsync($"/admin/sites/{site.Id}/delete",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["revision"] = site.Version.ToString()
            }));

        Assert.NotNull(await _db.Sites.Find(s => s.Id == site.Id).FirstOrDefaultAsync());
        var page = await _client.GetStringAsync("/admin/sites");
        Assert.Contains("programmes still take place at this site", page);
        Assert.Contains(site.Name, page);
    }

    [Fact]
    public async Task HomepagePlaces_FifthIsRefusedAndAFreedPositionIsReused()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");
        var form = SiteForm(token, "Homepage Tower", "homepage-tower", "Test City");
        form["Input.ImagesCsv"] = "/images/sites/petra/img0.jpg";
        form["Input.ShowOnHomepage"] = "true";
        var second = await _db.Sites.Find(s => s.HomePlace == 2).SingleAsync();
        try
        {
            // The form says so before anything is sent.
            Assert.Contains("The homepage is full: Itsukushima", await (await _client.GetAsync("/admin/sites/new")).BodyAsync());
            var refused = await (await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(form))).BodyAsync();
            Assert.Contains("The homepage is full: Itsukushima", refused);
            Assert.Contains(second.Name, refused);
            Assert.False(await _db.Sites.Find(s => s.Slug == "homepage-tower").AnyAsync());

            await _db.Sites.UpdateOneAsync(s => s.Id == second.Id, Builders<HeritageSite>.Update.Set(s => s.HomePlace, null));
            Assert.Equal(HttpStatusCode.Redirect, (await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(form))).StatusCode);
            var tower = await _db.Sites.Find(s => s.Slug == "homepage-tower").SingleAsync();
            Assert.Equal(2, tower.HomePlace);
            Assert.Contains("On homepage, number 2", await _client.GetStringAsync("/admin/sites"));

            // Saving again keeps the position; clearing the box frees it.
            form["Input.Id"] = tower.Id;
            foreach (var (value, place) in new (string, int?)[] { ("true", 2), ("false", null) })
            {
                form["Input.Revision"] = (await _db.Sites.Find(s => s.Id == tower.Id).SingleAsync()).Revision.ToString();
                form["Input.ShowOnHomepage"] = value;
                Assert.Equal(HttpStatusCode.Redirect, (await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(form))).StatusCode);
                Assert.Equal(place, (await _db.Sites.Find(s => s.Id == tower.Id).SingleAsync()).HomePlace);
            }
        }
        finally
        {
            await _db.Sites.DeleteOneAsync(s => s.Slug == "homepage-tower");
            await _db.Sites.UpdateOneAsync(s => s.Id == second.Id, Builders<HeritageSite>.Update.Set(s => s.HomePlace, second.HomePlace));
        }
    }

    [Fact]
    public async Task EditSite_AssociatedLocation_HighlightsLocations()
    {
        var location = await _db.Sites.Find(s => s.IsAssociated).FirstOrDefaultAsync();
        Assert.NotNull(location);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync($"/admin/sites/{location.Id}/edit");
        Assert.Contains("<title>Edit " + location.Name, WebUtility.HtmlDecode(html));
        Assert.Matches("<a class=\"on\" href=\"/admin/locations\"", html);
    }

    [Theory]
    [InlineData("sites", false)]
    [InlineData("locations", true)]
    public async Task NewSite_SelectedSection_SelectsCorrectKind(string section, bool associated)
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
