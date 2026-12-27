using System.Net;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class StaffFormTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string UnknownId = "0123456789abcdef01234567";

    private static SiteInput Place() => new()
    {
        Name = "Market hall", Slug = "staff-" + Guid.NewGuid().ToString("N"), Location = "York", CountryCode = "GB",
        Category = "Temples", HistoricalBackground = "Built in 1400", ArchitectureSignificance = "Stone arches",
        CulturalBackground = "A meeting point", ImagesCsv = "/images/sites/petra/img0.jpg"
    };

    private async Task<(EditResult Result, HeritageSite? Saved)> SaveAsync(SiteInput input)
    {
        using var scope = _factory.Services.CreateScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<AdminSitesService>().SaveAsync(input);
            return (result, await _db.Sites.Find(s => s.Slug == input.Slug).FirstOrDefaultAsync());
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == input.Slug); }
    }

    /// <summary>Sends a staff form and returns the page that follows it, with its message.</summary>
    private async Task<string> SubmitAsync(string formPage, string action, params (string Key, string Value)[] fields)
    {
        // Its own session: a message is shown once and must not be consumed by another test.
        using var staff = _factory.NewPeer();
        await Http.LoginAsync(staff, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var body = fields.ToDictionary(f => f.Key, f => f.Value);
        body["__RequestVerificationToken"] = await Http.TokenAsync(staff, formPage);
        using var response = await staff.PostAsync(action, new FormUrlEncodedContent(body));
        return WebUtility.HtmlDecode(response.StatusCode == HttpStatusCode.Redirect
            ? await staff.GetStringAsync(response.Headers.Location) : await response.BodyAsync());
    }

    [Theory]
    [InlineData("90", "180", null)]
    [InlineData("-90", "-180", null)]
    [InlineData("0", "0", null)]
    [InlineData(" 13.4125 ", "103.8667", null)]
    [InlineData("", "", null)]
    [InlineData(null, null, null)]
    [InlineData("90.0001", "0", "Lat")]
    [InlineData("-91", "0", "Lat")]
    [InlineData("13,4125", "0", "Lat")]
    [InlineData("north", "0", "Lat")]
    [InlineData("NaN", "0", "Lat")]
    [InlineData("Infinity", "0", "Lat")]
    [InlineData("0", "180.0001", "Lon")]
    [InlineData("0", "-181", "Lon")]
    [InlineData("0", "103°52'", "Lon")]
    [InlineData("0", "NaN", "Lon")]
    public async Task SitePosition_MustBeARealCoordinate(string? lat, string? lon, string? wrongField)
    {
        var input = Place();
        (input.Lat, input.Lon) = (lat, lon);
        var (result, saved) = await SaveAsync(input);
        if (wrongField is null)
        {
            Assert.True(result.Outcome == Outcome.Success, result.Message);
            Assert.Equal(string.IsNullOrWhiteSpace(lat), saved!.Lat is null);
        }
        else
        {
            Assert.Equal(wrongField, result.Field);
            Assert.Null(saved);
        }
    }

    public static TheoryData<string, string?> SiteMistakes() => new()
    {
        { nameof(SiteInput.CountryCode), null }, { nameof(SiteInput.CountryCode), "XX" }, { nameof(SiteInput.CountryCode), "vn" },
        { nameof(SiteInput.Category), "Castles" }, { nameof(SiteInput.Category), "temples" }, { nameof(SiteInput.Category), "" },
        { nameof(SiteInput.CulturalBackground), " " }, { nameof(SiteInput.CulturalBackground), null },
        { nameof(SiteInput.ImagesCsv), "javascript:alert(1)" }, { nameof(SiteInput.ImagesCsv), "/images/sites/petra/img0.jpg, //evil.example/a.jpg" },
        { nameof(SiteInput.CoverImage), "/images/sites/petra/img1.jpg" },
        { nameof(SiteInput.Video), "https://example.test/film.webm" }, { nameof(SiteInput.Video), "/images/sites/petra/img0.jpg" },
        { nameof(SiteInput.ExplainerVideo), "/videos/explainers/none.webm" },
        { nameof(SiteInput.TimelineText), "1400" }, { nameof(SiteInput.QuoteText), "No source" }
    };

    [Theory]
    [MemberData(nameof(SiteMistakes))]
    public async Task Site_OneMistake_PointsToThatFieldAndSavesNothing(string property, string? value)
    {
        var input = Place();
        typeof(SiteInput).GetProperty(property)!.SetValue(input, value);
        var (result, saved) = await SaveAsync(input);
        Assert.Equal((Outcome.Invalid, property), (result.Outcome, result.Field));
        Assert.Null(saved);
    }

    [Theory]
    [InlineData("not-an-id")]
    [InlineData(UnknownId)]
    public async Task SiteEdit_UnknownPlace_IsMissingAndNotRecreated(string id)
    {
        var input = Place();
        (input.Id, input.Revision) = (id, 0);
        var (result, saved) = await SaveAsync(input);
        Assert.Equal(Outcome.Missing, result.Outcome);
        Assert.Null(saved);
    }

    [Theory]
    [InlineData("Input.Name", 120, "Name must be 120 characters or fewer.")]
    [InlineData("Input.Location", 120, "Location must be 120 characters or fewer.")]
    public async Task SiteForm_TooLongText_ExplainsTheLimitAndKeepsTheDraft(string field, int max, string message)
    {
        var fields = SiteForm("", "Long text", "too-long-" + Guid.NewGuid().ToString("N"), "York");
        fields[field] = new string('n', max + 1);
        var page = await SubmitAsync("/admin/sites/new", "/admin/sites", [.. fields.Select(f => (f.Key, f.Value))]);
        Assert.Contains(message, page);
        Assert.Contains(fields[field], page);
        Assert.False(await _db.Sites.Find(s => s.Slug == fields["Input.Slug"]).AnyAsync());
    }

    [Theory]
    [InlineData("", "Enter a name for the category.")]
    [InlineData("   ", "Enter a name for the category.")]
    [InlineData("TEMPLES", "The category \"TEMPLES\" already exists.")]
    [InlineData(" Forts ", "The category \"Forts\" already exists.")]
    [InlineData("12345678901234567890123456789012345678901", "Category names must be 40 characters or fewer.")]
    public async Task Category_InvalidName_ExplainsWhy(string name, string message)
    {
        var before = await _db.Categories.CountDocumentsAsync(_ => true);
        Assert.Contains(message, await SubmitAsync("/admin/categories", "/admin/categories", ("name", name)));
        Assert.Equal(before, await _db.Categories.CountDocumentsAsync(_ => true));
    }

    [Fact]
    public async Task Category_NewAndUnused_CanBeAddedAndDeleted()
    {
        const string name = "Gardens & Parks";
        try
        {
            Assert.Contains("Category added.", await SubmitAsync("/admin/categories", "/admin/categories", ("name", name)));
            var saved = await _db.Categories.Find(c => c.Name == name).SingleAsync();
            Assert.Contains("Category deleted.", await SubmitAsync("/admin/categories", $"/admin/categories/{saved.Id}/delete"));
            Assert.False(await _db.Categories.Find(c => c.Name == name).AnyAsync());
        }
        finally { await _db.Categories.DeleteManyAsync(c => c.Name == name); }
    }

    [Theory]
    [InlineData("", "a@b.co", "", "", "Address and email are required.")]
    [InlineData("1 Street", " ", "", "", "Address and email are required.")]
    [InlineData("1 Street", "not-an-email", "", "", "Enter a valid email address.")]
    [InlineData("201", "a@b.co", "", "", "exceeds the allowed length")]
    [InlineData("1 Street", "a@b.co", "41", "", "exceeds the allowed length")]
    [InlineData("1 Street", "a@b.co", "", "201", "exceeds the allowed length")]
    [InlineData("1 Street", "office@example.test", "abc", "", "phone number")]
    public async Task ContactDetails_InvalidValue_KeepsThePublishedDetails(string address, string email, string phone, string note, string message)
    {
        // A bare number stands for a text of that length.
        static string Expand(string value) => int.TryParse(value, out var length) ? new string('x', length) : value;
        var before = await _db.ContactInfos.Find(_ => true).SingleAsync();
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<AdminContactService>()
            .SaveAsync(Expand(address), Expand(phone), email, Expand(note), before.Revision);
        Assert.Equal(Outcome.Invalid, result.Outcome);
        Assert.Contains(message, result.Message);
        Assert.Equal(before.Revision, (await _db.ContactInfos.Find(_ => true).SingleAsync()).Revision);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(9999L)]
    public async Task ContactDetails_OutdatedForm_IsAConflict(long? revision)
    {
        var before = await _db.ContactInfos.Find(_ => true).SingleAsync();
        await _db.ContactInfos.UpdateOneAsync(c => c.Id == before.Id, Builders<ContactInfo>.Update.Set(c => c.Revision, 5));
        try
        {
            using var scope = _factory.Services.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<AdminContactService>()
                .SaveAsync("Other street", "", "other@example.test", "", revision);
            Assert.Equal(Outcome.Conflict, result.Outcome);
            Assert.Equal(before.Address, (await _db.ContactInfos.Find(_ => true).SingleAsync()).Address);
        }
        finally { await _db.ContactInfos.ReplaceOneAsync(c => c.Id == before.Id, before); }
    }

    [Theory]
    [InlineData("", "Text")]
    [InlineData("Title", " ")]
    [InlineData("81", "Text")]
    [InlineData("Title", "20001")]
    public async Task AboutPage_InvalidText_IsNotPublished(string title, string content)
    {
        static string Expand(string value) => int.TryParse(value, out var length) ? new string('x', length) : value;
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<AdminAboutService>();
        var before = (await service.FindAsync("mission"))!;
        var result = await service.SaveAsync(
            new AboutPage { Id = before.Id, Slug = before.Slug, Title = Expand(title), Content = Expand(content) }, before.Revision);
        Assert.Equal(Outcome.Invalid, result.Outcome);
        Assert.Equal(before.Content, (await service.FindAsync("mission"))!.Content);
    }

    [Theory]
    [InlineData("", "/images/sites/petra/img0.jpg", "", "Enter a caption")]
    [InlineData("161", "/images/sites/petra/img0.jpg", "", "160 characters")]
    [InlineData("Caption", "", "", "Choose an image to upload")]
    [InlineData("Caption", "/images/sites/petra/none.jpg", "", "unavailable")]
    [InlineData("Caption", "/images/sites/petra/img0.jpg", "site:" + UnknownId, "Choose an existing site or programme")]
    [InlineData("Caption", "/images/sites/petra/img0.jpg", "event:" + UnknownId, "Choose an existing site or programme")]
    [InlineData("Caption", "/images/sites/petra/img0.jpg", "page:" + UnknownId, "Choose an existing site or programme")]
    [InlineData("Caption", "/images/sites/petra/img0.jpg", "site:petra", "Choose an existing site or programme")]
    [InlineData("Caption", "/images/sites/petra/img0.jpg", "petra", "Choose an existing site or programme")]
    public async Task GalleryPhoto_InvalidEntry_ExplainsWhy(string caption, string url, string target, string message)
    {
        if (int.TryParse(caption, out var length)) caption = new string('x', length);
        var before = await _db.Gallery.CountDocumentsAsync(_ => true);
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<AdminGalleryService>().AddAsync(caption, url, "site", target, null);
        Assert.Equal(Outcome.Invalid, result.Outcome);
        Assert.Contains(message, result.Message);
        Assert.Equal(before, await _db.Gallery.CountDocumentsAsync(_ => true));
    }

    [Theory]
    [InlineData("member@", "Test member")]
    [InlineData("TEST MEM", "Test member")]
    [InlineData(".*", null)]
    [InlineData("nobody-here", null)]
    [InlineData(TestAppFactory.AdminEmail, null)]
    public async Task MemberSearch_LiteralText_FindsMembersOnly(string query, string? expected)
    {
        var page = await (await _factory.AdminAsync()).GetStringAsync("/admin/members?q=" + Uri.EscapeDataString(query));
        Assert.Equal(expected is not null, page.Contains(TestAppFactory.MemberEmail));
    }

    [Theory]
    [InlineData("", "Write a reply before saving.")]
    [InlineData("  ", "Write a reply before saving.")]
    [InlineData("5001", "Reply must be 5000 characters or fewer.")]
    public async Task QuestionReply_InvalidText_LeavesTheQuestionOpen(string reply, string message)
    {
        if (int.TryParse(reply, out var length)) reply = new string('x', length);
        var question = new MemberQuery { UserId = await TestMemberIdAsync(), Subject = "Opening hours", Message = "When?" };
        await _db.Queries.InsertOneAsync(question);
        try
        {
            Assert.Contains(message, await SubmitAsync("/admin/queries", $"/admin/queries/{question.Id}/reply", ("reply", reply), ("revision", "0")));
            Assert.Equal(DomainContracts.QueryOpen, (await _db.Queries.Find(q => q.Id == question.Id).SingleAsync()).Status);
        }
        finally { await _db.Queries.DeleteManyAsync(q => q.Id == question.Id); }
    }

    [Theory]
    [InlineData("/admin/categories", "/admin/categories/not-an-id/delete")]
    [InlineData("/admin/sites", "/admin/sites/not-an-id/delete")]
    [InlineData("/admin/events", "/admin/events/not-an-id/delete")]
    [InlineData("/admin/gallery", "/admin/gallery/not-an-id/delete")]
    [InlineData("/admin/contact", "/admin/contact/messages/not-an-id/delete")]
    [InlineData("/admin/queries", "/admin/queries/not-an-id/reply")]
    [InlineData("/admin/categories", "/admin/categories/" + UnknownId + "/delete")]
    [InlineData("/admin/sites", "/admin/sites/" + UnknownId + "/delete")]
    [InlineData("/admin/gallery", "/admin/gallery/" + UnknownId + "/delete")]
    [InlineData("/admin/contact", "/admin/contact/messages/" + UnknownId + "/delete")]
    [InlineData("/admin/queries", "/admin/queries/" + UnknownId + "/reply")]
    public async Task RowAction_RowAlreadyGone_ReturnsToTheList(string page, string action)
    {
        using var staff = _factory.NewPeer();
        await Http.LoginAsync(staff, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        using var response = await staff.PostAsync(action, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await Http.TokenAsync(staff, "/admin/categories")
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(page, response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/admin/sites/" + UnknownId + "/edit")]
    [InlineData("/admin/events/" + UnknownId + "/edit")]
    [InlineData("/admin/events/" + UnknownId + "/interested")]
    [InlineData("/admin/about/none")]
    [InlineData("/admin/none")]
    public async Task StaffPage_UnknownRecord_ShowsTheFriendly404(string path)
    {
        using var response = await (await _factory.AdminAsync()).GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("does not exist on this site", await response.BodyAsync());
    }

    [Theory]
    [InlineData(403, 403, "do not have permission")]
    [InlineData(404, 404, "does not exist")]
    [InlineData(500, 500, "Something went wrong")]
    [InlineData(503, 503, "Something went wrong")]
    [InlineData(200, 500, "Something went wrong")]
    [InlineData(999, 500, "Something went wrong")]
    public async Task ErrorPage_Code_IsPlainLanguage(int code, int status, string message)
    {
        using var visitor = _factory.NewPeer();
        using var response = await visitor.GetAsync("/error/" + code);
        Assert.Equal(status, (int)response.StatusCode);
        var body = await response.BodyAsync();
        Assert.Contains(message, body);
        Assert.Contains($"Error {status}</p>", body);
    }

    [Theory]
    [InlineData("/", "")]
    [InlineData("/heritage-sites", "/sites")]
    [InlineData("/heritage-sites/petra", "/sites/petra")]
    [InlineData("/explore", "/explore")]
    [InlineData("/events", "/events")]
    [InlineData("/events/temple-walk", "/events/temple-walk")]
    [InlineData("/about", "/about")]
    [InlineData("/about/mission", "/about/mission")]
    [InlineData("/gallery", "/gallery")]
    [InlineData("/contact", "/contact")]
    [InlineData("/account", "/account")]
    [InlineData("/auth/register", "/register")]
    public async Task ApiHost_VisitorAddress_OpensTheWebsitePage(string path, string page)
    {
        using var visitor = _factory.NewPeer();
        using var response = await visitor.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("http://127.0.0.1:3200" + page, response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("tran quan", true)]
    [InlineData("TRẦN MINH", true)]
    [InlineData("dang", true)]
    [InlineData("tran hoa", false)]
    [InlineData(".*", false)]
    public async Task MemberSearch_ReadsEveryWordWithoutAccents(string query, bool found)
    {
        var user = new User { Name = "Trần Minh Quân Đặng", Email = UniqueEmail("accent"), PasswordHash = "x", Occupation = "Student" };
        await _db.Users.InsertOneAsync(user);
        try
        {
            var page = await (await _factory.AdminAsync()).GetStringAsync("/admin/members?q=" + Uri.EscapeDataString(query));
            Assert.Equal(found, page.Contains("/admin/members/" + user.Id));
        }
        finally { await _db.Users.DeleteOneAsync(u => u.Id == user.Id); }
    }
}
