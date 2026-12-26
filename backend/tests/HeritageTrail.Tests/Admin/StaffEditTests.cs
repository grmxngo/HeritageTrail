using System.Net;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Models;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>Renaming a category, editing a gallery photograph and changing the picture of an About page.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class StaffEditTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string UnknownId = "0123456789abcdef01234567";
    private const string Petra = "/images/sites/petra/img0.jpg";

    /// <summary>Opens a staff form and sends it, with a file when one is given.</summary>
    private async Task<(HttpStatusCode Status, string Page)> PostAsync(string formPage, string action,
        Dictionary<string, string> fields, byte[]? photo = null, string field = "photo")
    {
        using var staff = _factory.NewPeer();
        await Http.LoginAsync(staff, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        using var body = new MultipartFormDataContent
        {
            { new StringContent(await Http.TokenAsync(staff, formPage)), "__RequestVerificationToken" }
        };
        foreach (var (key, value) in fields) body.Add(new StringContent(value), key);
        if (photo is not null) body.Add(new ByteArrayContent(photo), field, "picture.png");
        using var response = await staff.PostAsync(action, body);
        var page = response.StatusCode == HttpStatusCode.Redirect
            ? await staff.GetStringAsync(response.Headers.Location) : await response.BodyAsync();
        return (response.StatusCode, WebUtility.HtmlDecode(page));
    }

    // ---- Categories

    private async Task<(Category Category, HeritageSite Linked, HeritageSite Old)> CategoryWithSitesAsync()
    {
        var category = new Category { Name = "Halls " + Guid.NewGuid().ToString("N")[..8] };
        HeritageSite Site(string? categoryId) => new()
        {
            Name = "Hall", Slug = "hall-" + Guid.NewGuid().ToString("N"), Location = "York",
            Category = category.Name, CategoryId = categoryId
        };
        await _db.Categories.InsertOneAsync(category);
        // The second site has only the name, as records had before categories got an id.
        var (linked, old) = (Site(category.Id), Site(null));
        await _db.Sites.InsertManyAsync([linked, old]);
        return (category, linked, old);
    }

    private async Task RemoveAsync(Category category)
    {
        await _db.Sites.DeleteManyAsync(s => s.Name == "Hall" && (s.CategoryId == category.Id || s.Category == category.Name));
        await _db.Categories.DeleteOneAsync(c => c.Id == category.Id);
    }

    [Fact]
    public async Task CategoryRename_UpdatesItsSitesAndNoOthers()
    {
        var (category, linked, old) = await CategoryWithSitesAsync();
        var temples = await _db.Sites.CountDocumentsAsync(s => s.Category == "Temples");
        try
        {
            var edit = $"/admin/categories/{category.Id}/edit";
            var form = await (await _factory.AdminAsync()).GetStringAsync(edit);
            Assert.Contains("2 sites will show the new name.", form);
            var (_, page) = await PostAsync(edit, $"/admin/categories/{category.Id}",
                new() { ["original"] = category.Name, ["name"] = "  Great halls " });
            Assert.Contains("Category renamed.", page);
            Assert.Equal("Great halls", (await _db.Categories.Find(c => c.Id == category.Id).SingleAsync()).Name);
            foreach (var id in new[] { linked.Id, old.Id })
            {
                var site = await _db.Sites.Find(s => s.Id == id).SingleAsync();
                Assert.Equal(("Great halls", category.Id, 1L), (site.Category, site.CategoryId!, site.Revision));
            }
            Assert.Equal(temples, await _db.Sites.CountDocumentsAsync(s => s.Category == "Temples"));
            using var listing = Json(await _client.GetStringAsync("/api/v1/sites?category=Great%20halls"));
            Assert.Equal(2, listing.RootElement.GetProperty("total").GetInt32());
        }
        finally { await RemoveAsync(category); }
    }

    [Theory]
    [InlineData(" ", "Enter a name for the category.")]
    [InlineData("temples", "The category \"temples\" already exists.")]
    [InlineData("12345678901234567890123456789012345678901", "Category names must be 40 characters or fewer.")]
    public async Task CategoryRename_InvalidName_KeepsTheTypedTextAndChangesNothing(string name, string message)
    {
        var (category, linked, _) = await CategoryWithSitesAsync();
        try
        {
            var (status, page) = await PostAsync($"/admin/categories/{category.Id}/edit", $"/admin/categories/{category.Id}",
                new() { ["original"] = category.Name, ["name"] = name });
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(message, page);
            Assert.Contains($"value=\"{name.Trim()}\"", page);
            Assert.Equal(category.Name, (await _db.Categories.Find(c => c.Id == category.Id).SingleAsync()).Name);
            Assert.Equal(category.Name, (await _db.Sites.Find(s => s.Id == linked.Id).SingleAsync()).Category);
        }
        finally { await RemoveAsync(category); }
    }

    [Fact]
    public async Task CategoryRename_OnlyTheLetterCase_IsAllowed()
    {
        var (category, linked, _) = await CategoryWithSitesAsync();
        try
        {
            await PostAsync("/admin/categories", $"/admin/categories/{category.Id}",
                new() { ["original"] = category.Name, ["name"] = category.Name.ToUpperInvariant() });
            Assert.Equal(category.Name.ToUpperInvariant(), (await _db.Sites.Find(s => s.Id == linked.Id).SingleAsync()).Category);
        }
        finally { await RemoveAsync(category); }
    }

    [Fact]
    public async Task CategoryRename_SameNameTypedWithSeparateAccents_ChangesNothing()
    {
        var category = new Category { Name = "Đền thờ " + Guid.NewGuid().ToString("N")[..6] };
        await _db.Categories.InsertOneAsync(category);
        try
        {
            var service = new AdminCategoriesService(_db);
            var result = await service.RenameAsync(category.Id, category.Name, category.Name.Normalize(System.Text.NormalizationForm.FormD));
            Assert.Equal(Outcome.Success, result.Outcome);
            Assert.NotEqual(Outcome.Success, (await service.AddAsync(category.Name.Normalize(System.Text.NormalizationForm.FormD))).Outcome);
            Assert.Equal(category.Name, (await _db.Categories.Find(c => c.Id == category.Id).SingleAsync()).Name);
        }
        finally { await _db.Categories.DeleteOneAsync(c => c.Id == category.Id); }
    }

    [Fact]
    public async Task CategoryRename_AfterSomeoneElseRenamedIt_IsAConflict()
    {
        var (category, linked, _) = await CategoryWithSitesAsync();
        try
        {
            var (status, page) = await PostAsync("/admin/categories", $"/admin/categories/{category.Id}",
                new() { ["original"] = "Name on an old form", ["name"] = "Mine" });
            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Contains("Open latest version", page);
            Assert.Equal(category.Name, (await _db.Sites.Find(s => s.Id == linked.Id).SingleAsync()).Category);
        }
        finally { await RemoveAsync(category); }
    }

    [Fact]
    public async Task CategoryRename_SiteFormOpenedBefore_CannotBringTheOldNameBack()
    {
        var (category, linked, _) = await CategoryWithSitesAsync();
        try
        {
            using var scope = _factory.Services.CreateScope();
            var renamed = await scope.ServiceProvider.GetRequiredService<AdminCategoriesService>()
                .RenameAsync(category.Id, category.Name, "Renamed halls");
            Assert.Equal(Web.Application.Common.Outcome.Success, renamed.Outcome);
            var form = SiteForm("", "Hall", linked.Slug, "York");
            form.Remove("__RequestVerificationToken");
            (form["Input.Id"], form["Input.Revision"], form["Input.Category"]) = (linked.Id, "0", category.Name);
            await PostAsync($"/admin/sites/{linked.Id}/edit", "/admin/sites", form);
            Assert.Equal("Renamed halls", (await _db.Sites.Find(s => s.Id == linked.Id).SingleAsync()).Category);
        }
        finally { await RemoveAsync(category); }
    }

    // ---- Gallery

    private async Task<GalleryItem> PhotoAsync()
    {
        var item = new GalleryItem { Caption = "Before " + Guid.NewGuid().ToString("N"), ImageUrl = Petra, RefType = "site" };
        await _db.Gallery.InsertOneAsync(item);
        return item;
    }

    [Fact]
    public async Task GalleryEdit_ChangesCaptionAndLinkButNotThePicture()
    {
        var item = await PhotoAsync();
        var programme = await _db.Events.Find(_ => true).FirstAsync();
        try
        {
            var edit = $"/admin/gallery/{item.Id}/edit";
            var (_, page) = await PostAsync(edit, $"/admin/gallery/{item.Id}", new()
            {
                ["revision"] = "0", ["caption"] = " Lanterns & light ", ["refType"] = "site", ["refTarget"] = "event:" + programme.Id
            });
            Assert.Contains("Image updated.", page);
            var saved = await _db.Gallery.Find(g => g.Id == item.Id).SingleAsync();
            Assert.Equal(("Lanterns & light", "event", programme.Id, Petra, 1L),
                (saved.Caption, saved.RefType, saved.RefId!, saved.ImageUrl, saved.Revision));
            var form = await (await _factory.AdminAsync()).GetStringAsync(edit);
            Assert.Matches($"value=\"event:{programme.Id}\"[^>]*selected", form);

            // Choosing "No link" removes the link.
            await PostAsync(edit, $"/admin/gallery/{item.Id}", new()
            {
                ["revision"] = "1", ["caption"] = "Lanterns", ["refType"] = "event", ["refTarget"] = ""
            });
            Assert.Null((await _db.Gallery.Find(g => g.Id == item.Id).SingleAsync()).RefId);
            Assert.DoesNotContain("revision", await _client.GetStringAsync("/api/v1/gallery"));
        }
        finally { await _db.Gallery.DeleteOneAsync(g => g.Id == item.Id); }
    }

    [Theory]
    [InlineData("0", " ", "", HttpStatusCode.OK, "Enter a caption for the image.")]
    [InlineData("0", "Mine", "site:" + UnknownId, HttpStatusCode.OK, "Choose an existing site or programme")]
    [InlineData("0", "Mine", "page:1", HttpStatusCode.OK, "Choose an existing site or programme")]
    [InlineData("7", "Mine", "", HttpStatusCode.Conflict, "Open latest version")]
    [InlineData("", "Mine", "", HttpStatusCode.Conflict, "Open latest version")]
    public async Task GalleryEdit_RefusedSave_ExplainsWhyAndChangesNothing(string revision, string caption, string target,
        HttpStatusCode expected, string message)
    {
        var item = await PhotoAsync();
        try
        {
            var (status, page) = await PostAsync($"/admin/gallery/{item.Id}/edit", $"/admin/gallery/{item.Id}",
                new() { ["revision"] = revision, ["caption"] = caption, ["refType"] = "site", ["refTarget"] = target });
            Assert.Equal(expected, status);
            Assert.Contains(message, page);
            Assert.Contains($"value=\"{caption.Trim()}\"", page);
            Assert.Equal(item.Caption, (await _db.Gallery.Find(g => g.Id == item.Id).SingleAsync()).Caption);
        }
        finally { await _db.Gallery.DeleteOneAsync(g => g.Id == item.Id); }
    }

    // ---- About pictures

    private static Dictionary<string, string> AboutForm(AboutPage page, string imageUrl = "", bool remove = false)
    {
        var form = new Dictionary<string, string>
        {
            ["revision"] = page.Revision.ToString(), ["Page.Title"] = page.Title, ["Page.Content"] = page.Content, ["imageUrl"] = imageUrl
        };
        if (remove) form["removeImage"] = "true";
        return form;
    }

    private async Task<AboutPage> AboutAsync() => await _db.AboutPages.Find(p => p.Slug == "mission").SingleAsync();

    [Fact]
    public async Task AboutPicture_UploadThenLibraryThenRemove_KeepsOnlyTheFileInUse()
    {
        var before = await AboutAsync();
        const string path = "/admin/about/mission";
        try
        {
            Assert.Contains("About page updated.", (await PostAsync(path, path, AboutForm(before, Petra, true), PixelPng)).Page);
            var uploaded = await AboutAsync();
            // A chosen file comes before the address and before the "remove" box.
            Assert.StartsWith(TestAssetStore.UploadRoot, uploaded.HeroImage);
            Assert.True(_factory.Assets.Objects.ContainsKey(uploaded.HeroImage!));

            // Saving the text alone keeps the picture.
            await PostAsync(path, path, AboutForm(uploaded));
            var same = await AboutAsync();
            Assert.Equal(uploaded.HeroImage, same.HeroImage);
            Assert.True(_factory.Assets.Objects.ContainsKey(same.HeroImage!));

            await PostAsync(path, path, AboutForm(same, Petra));
            var library = await AboutAsync();
            Assert.Equal(Petra, library.HeroImage);
            Assert.False(_factory.Assets.Objects.ContainsKey(uploaded.HeroImage!));

            await PostAsync(path, path, AboutForm(library, remove: true));
            Assert.Null((await AboutAsync()).HeroImage);
            Assert.Equal(HttpStatusCode.OK, (await (await _factory.AdminAsync()).GetAsync(path)).StatusCode);
        }
        finally { await _db.AboutPages.ReplaceOneAsync(p => p.Id == before.Id, before); }
    }

    [Theory]
    [InlineData("/images/sites/petra/none.jpg", "unavailable")]
    [InlineData("javascript:alert(1)", "unavailable")]
    public async Task AboutPicture_UnknownAddress_KeepsThePageAndTheTypedAddress(string address, string message)
    {
        var before = await AboutAsync();
        var (status, page) = await PostAsync("/admin/about/mission", "/admin/about/mission", AboutForm(before, address));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(message, page);
        Assert.Contains($"value=\"{address}\"", page);
        Assert.Equal((before.HeroImage, before.Revision), ((await AboutAsync()).HeroImage, (await AboutAsync()).Revision));
    }

    [Fact]
    public async Task AboutPicture_RefusedSave_LeavesNoUploadedFile()
    {
        var before = await AboutAsync();
        var files = _factory.Assets.Objects.Count;
        var outdated = AboutForm(before);
        outdated["revision"] = "99";
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync("/admin/about/mission", "/admin/about/mission", outdated, PixelPng)).Status);
        var (status, page) = await PostAsync("/admin/about/mission", "/admin/about/mission", AboutForm(before), "MZ not a picture"u8.ToArray());
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("picture.png: ", page);
        Assert.Contains("Select your upload again", page);
        Assert.Equal(files, _factory.Assets.Objects.Count);
        Assert.Equal(before.HeroImage, (await AboutAsync()).HeroImage);
    }

    [Fact]
    public async Task AboutTextPicture_IsReplacedOnItsOwnLineAndTheOldUploadGoes()
    {
        var before = await _db.AboutPages.Find(p => p.Slug == "team").SingleAsync();
        const string path = "/admin/about/team", portrait = "/brand/people/mai-trinh.jpg";
        try
        {
            var (_, form) = await PostAsync(path, path, AboutForm(before, "not a picture"));
            Assert.Contains($"name=\"picture:{portrait}\"", form);
            Assert.Contains("Replace the picture of Mai Trinh", form);

            await PostAsync(path, path, AboutForm(before), PixelPng, "picture:" + portrait);
            var first = await _db.AboutPages.Find(p => p.Slug == "team").SingleAsync();
            var uploaded = Assert.Single(AboutText.Uploads(first.Content));
            Assert.Equal(before.Content.Replace(portrait, uploaded), first.Content);
            Assert.True(_factory.Assets.Objects.ContainsKey(uploaded));

            await PostAsync(path, path, AboutForm(first), PixelPng, "picture:" + uploaded);
            var second = await _db.AboutPages.Find(p => p.Slug == "team").SingleAsync();
            Assert.False(_factory.Assets.Objects.ContainsKey(uploaded));
            Assert.True(_factory.Assets.Objects.ContainsKey(Assert.Single(AboutText.Uploads(second.Content))));

            // An upload that is gone cannot come back through the text.
            Assert.Contains("no longer available", (await PostAsync(path, path,
                AboutForm(new AboutPage { Title = second.Title, Content = first.Content, Revision = second.Revision }))).Page);
        }
        finally { await _db.AboutPages.ReplaceOneAsync(p => p.Id == before.Id, before); }
    }

    [Fact]
    public async Task AboutTextPicture_RefusedFile_ChangesNothing()
    {
        var before = await AboutAsync();
        var files = _factory.Assets.Objects.Count;
        var address = AboutText.Pictures(before.Content)[0].Address;
        var (_, page) = await PostAsync("/admin/about/mission", "/admin/about/mission", AboutForm(before),
            "MZ not a picture"u8.ToArray(), "picture:" + address);
        Assert.Contains("picture.png: ", page);
        Assert.Equal((before.Content, before.Revision), ((await AboutAsync()).Content, (await AboutAsync()).Revision));
        Assert.Equal(files, _factory.Assets.Objects.Count);
    }

    [Fact]
    public void AboutText_FindsPicturesOfSectionsAndCardsOnly()
    {
        const string text = "See /images/a.jpg\n## Walks | /images/b.jpg\r\nMai | Editor | Text | petra | /brand/c.svg\nReed | Guide | Text | petra\nPlace | /images/b.jpg";
        Assert.Equal([new("Walks", "/images/b.jpg"), new("Mai", "/brand/c.svg"), new("Place", "/images/b.jpg")], AboutText.Pictures(text));
        Assert.Equal(text.Replace("| /images/b.jpg", "| /images/d.jpg"), AboutText.Replace(text, "/images/b.jpg", "/images/d.jpg"));
    }

    // ---- Small rules

    [Fact]
    public async Task GalleryAdd_RefusedUpload_KeepsTheTypedCaptionOnce()
    {
        var (status, page) = await PostAsync("/admin/gallery", "/admin/gallery",
            new() { ["caption"] = "Lanterns in Huế", ["refType"] = "event", ["refTarget"] = "", ["imageUrl"] = "" }, "MZ"u8.ToArray());
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Contains("value=\"Lanterns in Huế\"", page);
        Assert.DoesNotContain("Lanterns in Huế", WebUtility.HtmlDecode(await (await _factory.AdminAsync()).GetStringAsync("/admin/gallery")));
    }

    [Theory]
    [InlineData("21.03", "")]
    [InlineData("", "105.85")]
    public async Task SitePosition_OneHalf_IsRefused(string lat, string lon)
    {
        var form = SiteForm("", "Half", "half-" + Guid.NewGuid().ToString("N"), "York");
        form.Remove("__RequestVerificationToken");
        (form["Input.Lat"], form["Input.Lon"], form["Input.ImagesCsv"]) = (lat, lon, Petra);
        Assert.Contains("Enter both latitude and longitude", (await PostAsync("/admin/sites/new", "/admin/sites", form)).Page);
        Assert.False(await _db.Sites.Find(s => s.Slug == form["Input.Slug"]).AnyAsync());
    }

    [Theory]
    [InlineData("Đền Ngọc Sơn", "den-ngoc-son", "den ngoc")]
    [InlineData("Straße Łódź", "strasse-lodz", "lodz strasse")]
    public async Task SiteName_LettersWithoutAnAccentForm_KeepTheirPlainSpelling(string name, string slug, string typed)
    {
        Assert.Equal(slug, Web.Application.Common.Slug.Create(name));
        var site = new HeritageSite
        {
            Name = name, Slug = "letters-" + Guid.NewGuid().ToString("N"), Category = "Temples", Location = "Hanoi",
            SearchText = SiteSearch.Text(name, "Hanoi", null, null)
        };
        await _db.Sites.InsertOneAsync(site);
        try { Assert.Contains(site.Slug, await _client.GetStringAsync("/api/v1/sites?q=" + Uri.EscapeDataString(typed))); }
        finally { await _db.Sites.DeleteOneAsync(s => s.Id == site.Id); }
    }

    // ---- All three

    [Theory]
    [InlineData("/admin/categories/not-an-id")]
    [InlineData("/admin/categories/" + UnknownId)]
    [InlineData("/admin/gallery/not-an-id")]
    [InlineData("/admin/gallery/" + UnknownId)]
    public async Task EditForm_UnknownRecord_IsNotFound(string path)
    {
        using var form = await (await _factory.AdminAsync()).GetAsync(path + "/edit");
        Assert.Equal(HttpStatusCode.NotFound, form.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync("/admin/categories", path, new() { ["name"] = "A", ["caption"] = "A" })).Status);
    }

    [Theory]
    [InlineData("/admin/categories/" + UnknownId)]
    [InlineData("/admin/gallery/" + UnknownId)]
    public async Task EditForm_VisitorOrMissingToken_IsRefused(string path)
    {
        using var visitor = _factory.NewPeer();
        using var guest = await visitor.GetAsync(path + "/edit");
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);
        Assert.Contains("/login?next=", guest.Headers.Location!.OriginalString);
        using var forged = await (await _factory.AdminAsync()).PostAsync(path, new FormUrlEncodedContent([new("name", "A")]));
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
    }

    [Fact]
    public async Task Programmes_NextOneFirst_FinishedOnesLast()
    {
        var page = await (await _factory.AdminAsync()).GetStringAsync("/admin/events");
        var now = DateTime.UtcNow;
        var all = await _db.Events.Find(_ => true).ToListAsync();
        var expected = all.Where(e => e.EndDate >= now).OrderBy(e => e.StartDate)
            .Concat(all.Where(e => e.EndDate < now).OrderByDescending(e => e.StartDate));
        var positions = expected.Select(e => page.IndexOf($"/admin/events/{e.Id}/edit", StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.Order(), positions);
    }
}
