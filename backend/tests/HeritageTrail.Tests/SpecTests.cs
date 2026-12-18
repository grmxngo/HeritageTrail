using System.Net;
using System.Text.Json;
using System.Text;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Controllers.Api;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

public sealed partial class SpecTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly HttpClient _client;
    private readonly IHeritageTrailDb _db;

    public SpecTests(TestAppFactory factory)
    {
        _factory = factory;
        _client = factory.NewClient();
        _db = factory.Services.GetRequiredService<MongoContext>();
    }

    [Fact]
    public async Task Once_resumes_a_partial_gallery_write_and_preserves_later_edits()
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
            Assert.Equal("/brand/illustrations/fieldwork.svg", team.HeroImage);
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
    public async Task Related_photographs_return_only_matching_links(string kind)
    {
        var photo = await _db.Gallery.Find(g => g.RefType == kind && g.RefId != null).FirstAsync();
        var expected = await _db.Gallery.Find(g => g.RefType == kind && g.RefId == photo.RefId).ToListAsync();
        using var response = Json(await _client.GetStringAsync($"/api/v1/gallery/related?refType={kind}&refId={photo.RefId}"));
        var actual = response.RootElement.EnumerateArray().ToList();
        Assert.Equal(expected.Select(g => (g.Id, g.Caption)), actual.Select(g =>
            (g.GetProperty("id").GetString()!, g.GetProperty("caption").GetString()!)));
        Assert.All(actual, g => Assert.Equal(2, g.EnumerateObject().Count()));
    }

    [Fact]
    public async Task Programme_detail_resolves_the_linked_site()
    {
        var item = await _db.Events.Find(e => e.SiteId != null).FirstAsync();
        var site = await _db.Sites.Find(s => s.Id == item.SiteId).SingleAsync();
        using var response = Json(await _client.GetStringAsync("/api/v1/events/" + item.Slug));
        var summary = response.RootElement.GetProperty("site");
        Assert.Equal(site.Name, summary.GetProperty("name").GetString());
        Assert.Equal(site.Slug, summary.GetProperty("slug").GetString());
        Assert.Equal(site.Location, summary.GetProperty("location").GetString());
        Assert.Equal(3, summary.EnumerateObject().Count());
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/sites")]
    [InlineData("/admin/locations")]
    [InlineData("/admin/categories")]
    [InlineData("/admin/events")]
    [InlineData("/admin/about")]
    [InlineData("/admin/gallery")]
    [InlineData("/admin/members")]
    [InlineData("/admin/queries")]
    [InlineData("/admin/contact")]
    public async Task Admin_sections_resolve_their_views(string path)
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/html", response.Content.Headers.ContentType?.ToString());
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/sites")]
    [InlineData("/admin/locations")]
    [InlineData("/admin/categories")]
    [InlineData("/admin/events")]
    [InlineData("/admin/about")]
    [InlineData("/admin/gallery")]
    [InlineData("/admin/members")]
    [InlineData("/admin/queries")]
    [InlineData("/admin/contact")]
    public async Task Every_admin_section_rejects_members(string path)
    {
        await Http.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("http://localhost/auth/login", response.Headers.Location?.ToString());
    }

    private static string UniqueEmail(string prefix = "user") =>
        $"{prefix}-{Guid.NewGuid():N}@test.local";

    [Fact]
    public async Task Admin_AboutEdit_SavesTheRenderedFormAndUpdatesPublicContent()
    {
        const string path = "/admin/about/what-we-do";
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var form = await _client.GetStringAsync(path);
        Assert.Contains("name=\"Page.Title\"", form);
        Assert.Contains("name=\"Page.Content\"", form);
        var original = await _db.AboutPages.Find(x => x.Slug == "what-we-do").FirstAsync();
        var marker = Guid.NewGuid().ToString("N");
        try
        {
            var response = await _client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await Http.TokenAsync(_client, path),
                ["Page.Title"] = "Our work " + marker,
                ["Page.Content"] = "Public update " + marker,
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            using var visitor = _factory.NewClient();
            var pages = await visitor.GetStringAsync("/api/v1/about");
            Assert.Contains("Our work " + marker, pages);
            Assert.Contains("Public update " + marker, pages);
        }
        finally
        {
            await _db.AboutPages.ReplaceOneAsync(x => x.Id == original.Id, original);
        }
    }

    [Fact]
    public async Task CrossOrigin_mutation_is_rejected_without_creating_member()
    {
        var email = UniqueEmail();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/register")
        {
            Content = new StringContent($"{{\"name\":\"Visitor\",\"email\":\"{email}\",\"password\":\"Password123\"}}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Origin", "https://untrusted.example");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await _db.Users.CountDocumentsAsync(user => user.Email == email));
    }

    [Fact]
    public async Task Invitation_records_acceptance_and_includes_the_site_link()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var email = UniqueEmail("friend");
        var response = await _client.PostAsync("/api/v1/sites/angkor-wat/invite",
            new StringContent($"{{\"email\":\"{email}\"}}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(DomainContracts.MailAccepted, await response.Content.ReadAsStringAsync());
        var invitation = await _db.Invitations.Find(item => item.ToEmail == email).FirstOrDefaultAsync();
        Assert.NotNull(invitation);
        Assert.Equal(DomainContracts.MailAccepted, invitation.Status);
        var sent = Assert.Single(_factory.Mail.Messages, m => m.To == email);
        Assert.Contains("http://127.0.0.1:3200/sites/angkor-wat", sent.Body);
    }

    private async Task<HttpResponseMessage> RegisterAsync(string email, string password = "Password123") =>
        await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Test User\",\"email\":\"{email}\",\"password\":\"{password}\",\"occupation\":\"Student\"}}",
            Encoding.UTF8, "application/json"));

    [Fact]
    public async Task PreviewLogin_IsUnavailable_AndDoesNotCreateSession()
    {
        var response = await _client.GetAsync("/auth/dev-login?asUser=admin");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var me = await _client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Register_ValidUser_SignsInAndMeMatches()
    {
        var email = UniqueEmail();
        var resp = await RegisterAsync(email);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains(email, await resp.BodyAsync());

        var me = await _client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Contains(email, await me.BodyAsync());
    }

    [Fact]
    public async Task Register_DuplicateEmail_IsRejected()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);

        var second = await RegisterAsync(email);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already registered", await second.BodyAsync());
    }

    [Fact]
    public async Task Guest_AdminPage_RedirectsToLogin()
    {
        var resp = await _client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/auth/login", resp.Headers.Location?.ToString());
    }

    [Fact]
    public async Task NonAdminUser_AdminPage_IsDenied()
    {
        await Http.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var resp = await _client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/auth/login", resp.Headers.Location?.ToString());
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
    public async Task Search_RegexSyntax_IsTreatedAsLiteral(string query)
    {
        var response = await _client.GetAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"total\":0", await response.BodyAsync());
    }

    [Fact]
    public async Task AnonymousFollow_ReturnsJson401InsteadOfRedirect()
    {
        var response = await _client.PostAsync("/api/v1/events/temple-walk-angkor/interest",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("too-long")]
    public async Task Registration_RequiresValidOccupation(string? occupation)
    {
        var email = UniqueEmail();
        if (occupation == "too-long") occupation = new string('a', 201);
        var payload = JsonSerializer.Serialize(new { name = "Member", email, password = "Password123", occupation });
        var response = await _client.PostAsync("/api/v1/auth/register",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await _db.Users.CountDocumentsAsync(user => user.Email == email));
    }

    [Theory]
    [InlineData("Student")]
    [InlineData("Conservation specialist")]
    public async Task Registration_TrimsOccupation(string occupation)
    {
        var email = UniqueEmail();
        var payload = JsonSerializer.Serialize(new { name = "Member", email, password = "Password123", occupation = $"  {occupation}  " });
        var response = await _client.PostAsync("/api/v1/auth/register",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await _db.Users.Find(user => user.Email == email).FirstOrDefaultAsync();
        Assert.Equal(occupation, member?.Occupation);
    }

    [Fact]
    public async Task Registration_RetainsProfessionalDetails()
    {
        var email = UniqueEmail();
        var response = await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Researcher\",\"email\":\"{email}\",\"password\":\"Password123\",\"occupation\":\"Architect\",\"organization\":\"Museum\"}}",
            Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await _db.Users.Find(user => user.Email == email).FirstOrDefaultAsync();
        Assert.Equal("Architect", member?.Occupation);
        Assert.Equal("Museum", member?.Organization);
    }

    [Fact]
    public async Task Search_Category_FiltersSites()
    {
        var json = await _client.GetStringAsync("/api/v1/sites?category=Temples");
        Assert.Contains("Angkor Wat", json);
        Assert.DoesNotContain("\"name\":\"Petra\"", json);
    }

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
    public async Task Interest_Toggle_NeverDuplicates()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "temple-walk-angkor").FirstOrDefaultAsync();
        Assert.NotNull(ev);

        async Task<HttpResponseMessage> Toggle() =>
            await _client.PostAsync($"/api/v1/events/{ev.Slug}/interest", new StringContent("{}", Encoding.UTF8, "application/json"));

        // on
        var on = await Toggle();
        Assert.Contains("\"interested\":true", await on.BodyAsync());
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));

        // off (toggle removes)
        await Toggle();
        Assert.Equal(0, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));

        // on again — never more than one record
        await Toggle();
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));
    }

    [Fact]
    public async Task Interest_PastEvent_IsRejected()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "ming-wall-walk").FirstOrDefaultAsync();
        Assert.NotNull(ev);

        var resp = await _client.PostAsync($"/api/v1/events/{ev.Slug}/interest",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var count = await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Invite_InvalidEmail_IsNotRecorded()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var before = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);

        var resp = await _client.PostAsync("/api/v1/sites/angkor-wat/invite",
            new StringContent("{\"email\":\"not-an-email\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var after = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task Query_AdminReply_IsVisibleToUser()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", new StringContent(
            "{\"subject\":\"Opening hours\",\"message\":\"When does Angkor open on Mondays?\"}",
            Encoding.UTF8, "application/json"));

        var query = await _db.Queries.Find(q => q.Subject == "Opening hours").FirstOrDefaultAsync();
        Assert.NotNull(query);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var adminToken = await Http.TokenAsync(_client, "/admin/queries");
        await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = adminToken,
            ["reply"] = "Angkor opens daily at 07:30."
        }));

        var updated = await _db.Queries.Find(q => q.Id == query.Id).FirstOrDefaultAsync();
        Assert.Equal("Answered", updated?.Status);
        Assert.Contains("Angkor opens daily", updated?.Reply);
        Assert.Contains(_factory.Mail.Messages, m => m.To == TestAppFactory.MemberEmail && m.Body.Contains("Angkor opens daily"));

        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var account = await _client.GetStringAsync("/api/v1/account");
        Assert.Contains("Angkor opens daily", account);
    }

    /// <summary>"Our Programmes": a programme cannot end before it starts. The form is shown again with the
    ///  message, everything the admin typed is still in it, and nothing is stored.</summary>
    [Fact]
    public async Task Event_EndBeforeStart_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Schedule",
            ["slug"] = "broken-schedule",
            ["type"] = "walk",
            ["description"] = "Ends before it starts.",
            ["startDate"] = "2026-01-03T10:00",
            ["endDate"] = "2026-01-02T10:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        // The form comes back (HTTP 200, not a redirect) with the message and the typed title still in place.
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var form = await resp.BodyAsync();
        Assert.Contains("end date must be after the start date", form);
        Assert.Contains("value=\"Broken Schedule\"", form);

        // Nothing was stored.
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    /// <summary>A date that cannot be read must be refused, never silently stored as 01/01/0001.</summary>
    [Fact]
    public async Task Admin_SaveProgramme_WithUnreadableDate_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Unreadable Date",
            ["slug"] = "unreadable-date",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "not-a-date",
            ["endDate"] = "2030-01-05T11:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Enter a valid start date and time", await resp.BodyAsync());
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    [Fact]
    public async Task Gallery_missing_caption_preserves_existing_uploaded_image()
    {
        var key = Guid.NewGuid().ToString("N") + ".webp";
        var image = TestAssetStore.BaseUrl + key;
        _factory.Assets.Objects[image] = "existing image"u8.ToArray();
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, "/admin/gallery");
            var before = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
            var response = await _client.PostAsync("/admin/gallery", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["caption"] = " ",
                ["imageUrl"] = image
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.True(_factory.Assets.Objects.ContainsKey(image));
            Assert.Equal(before, await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty));
            Assert.Contains("Enter a caption", await _client.GetStringAsync("/admin/gallery"));
        }
        finally
        {
            await _factory.Assets.DeleteAsync(image);
        }
    }

    [Fact]
    public async Task Upload_Exe_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/gallery");

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        content.Add(new StringContent("Evil upload"), "caption");
        content.Add(new StringContent("site"), "refType");
        content.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("MZ fake exe")), "photo", "evil.exe");

        await _client.PostAsync("/admin/gallery", content);

        var after = await _db.Gallery.CountDocumentsAsync(FilterDefinition<GalleryItem>.Empty);
        Assert.Equal(before, after);

        var page = await _client.GetStringAsync("/admin/gallery");
        Assert.Contains("Only jpg, png and webp", page);
    }

    [Fact]
    public async Task Upload_Png_IsAcceptedAndServed()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/gallery");

        // 1x1 transparent PNG
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        content.Add(new StringContent("Uploaded pixel"), "caption");
        content.Add(new StringContent("site"), "refType");
        content.Add(new ByteArrayContent(png), "photo", "pixel.png");

        await _client.PostAsync("/admin/gallery", content);

        var item = await _db.Gallery.Find(g => g.Caption == "Uploaded pixel").FirstOrDefaultAsync();
        Assert.NotNull(item);
        Assert.StartsWith(TestAssetStore.BaseUrl, item.ImageUrl);
        Assert.EndsWith(".webp", item.ImageUrl);

        var bytes = _factory.Assets.Objects[item.ImageUrl];
        Assert.True(bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8));
        Assert.True(bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8));
    }

    // ---- Admin rules that keep the content clean. Each test pins one rule to its behaviour. --------------------------

    /// <summary>One transparent pixel as a PNG: the smallest valid image that can be uploaded.</summary>
    private static readonly byte[] PixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>A form for a new site with the given name, address and location; other tests add or change fields.</summary>
    private static Dictionary<string, string> SiteForm(string token, string name, string slug, string location) => new()
    {
        ["__RequestVerificationToken"] = token,
        ["Input.Name"] = name,
        ["Input.Slug"] = slug,
        ["Input.Category"] = "Temples",
        ["Input.Location"] = location,
        ["Input.HistoricalBackground"] = "Built for the test suite.",
        ["Input.ArchitectureSignificance"] = "Its arches are load-bearing.",
        ["Input.IsAssociated"] = "false"
    };

    /// <summary>Two sites must not share an address. The save is refused with a readable message on the form —
    ///  not with a server error — and what the admin typed is still there.</summary>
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

    /// <summary>A missing required field is reported on the form, and the rest of the input is kept.</summary>
    [Fact]
    public async Task Admin_SiteWithoutLocation_ShowsTheFormAgainWithTheTypedName()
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

    /// <summary>A photograph uploaded with the site form is validated, converted to WebP and attached to the site.</summary>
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

    /// <summary>Category names are unique: "Temples" cannot be added a second time.</summary>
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

    /// <summary>An empty reply changes nothing: the query stays open and the admin is told why.</summary>
    [Fact]
    public async Task Admin_ReplyWithoutText_KeepsTheQueryOpen()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", new StringContent(
            "{\"subject\":\"Silent reply\",\"message\":\"Will this stay open?\"}", Encoding.UTF8, "application/json"));

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var query = await _db.Queries.Find(q => q.Subject == "Silent reply").FirstOrDefaultAsync();
        Assert.NotNull(query);
        var token = await Http.TokenAsync(_client, "/admin/queries");
        var resp = await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["reply"] = ""
        }));

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("Write a reply", await _client.GetStringAsync("/admin/queries"));
        var after = await _db.Queries.Find(q => q.Id == query.Id).FirstOrDefaultAsync();
        Assert.Equal("Open", after?.Status);
        Assert.Null(after?.Reply);
    }

    /// <summary>A one-time message ("… already exists") travels to the next page in the "ht.flash" cookie; the page
    ///  that shows it takes the cookie away, and a page that carries no message sets none at all.</summary>
    [Fact]
    public async Task FlashMessage_TravelsInACookie_AndOrdinaryPagesSetNone()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/categories");

        // The refused request hands its message to the next page.
        var post = await _client.PostAsync("/admin/categories", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["name"] = "Temples"
        }));
        Assert.Contains("ht.flash", SetCookies(post));

        // The next page shows the message and clears the cookie.
        var page = await _client.GetAsync("/admin/categories");
        Assert.Contains("already exists", await page.BodyAsync());
        Assert.Contains("ht.flash", SetCookies(page));
        Assert.Contains("expires=thu, 01 jan 1970", SetCookies(page).ToLowerInvariant());

        // An ordinary page sends no flash cookie.
        var plain = await _client.GetAsync("/admin/members");
        Assert.DoesNotContain("ht.flash", SetCookies(plain));
    }

    /// <summary>All Set-Cookie headers of a response joined into one string ("" when there are none).</summary>
    private static string SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? string.Join(" ", values) : "";

    [Fact]
    public async Task MembersPage_DoesNotExposePasswordHashes()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync("/admin/members");
        Assert.DoesNotContain("PasswordHash", html);
        Assert.DoesNotContain("AQAAAA", html);
    }

    // ---- Problem-statement coverage. Each test below pins one requirement to its behaviour.

    private static JsonDocument Json(string body) => JsonDocument.Parse(body);

    private static List<string> SiteNames(JsonDocument listing) =>
        listing.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToList();

    /// <summary>ADMIN "Other Heritage Locations" / "List of Other associated Heritage Sites": an admin can add
    ///  one from its own admin page, and the public API lists the associated sites separately.</summary>
    [Fact]
    public async Task Admin_AddsAssociatedLocation_AndPublicApiListsItSeparately()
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

    /// <summary>The admin page for other heritage locations is part of the ADMIN module, so only an admin may open it.</summary>
    [Fact]
    public async Task Guest_OtherHeritageLocationsAdmin_RedirectsToLogin()
    {
        var resp = await _client.GetAsync("/admin/locations");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/auth/login", resp.Headers.Location?.ToString());
    }

    /// <summary>"Our Programmes": the four kinds the specification names all exist, a list can be narrowed
    ///  to one of them, and no other kind is accepted.</summary>
    [Fact]
    public async Task Programmes_CoverTheFourSpecifiedKinds_AndFilterByKind()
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

    /// <summary>An admin cannot save a programme whose kind is not one of the four.</summary>
    [Fact]
    public async Task Admin_SaveProgramme_WithUnknownKind_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);

        var token = await Http.TokenAsync(_client, "/admin/events/new");
        await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Kind",
            ["slug"] = "broken-kind",
            ["type"] = "bogus",
            ["description"] = "x",
            ["startDate"] = "2027-01-03T10:00",
            ["endDate"] = "2027-01-03T11:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    /// <summary>The admin form takes clock times at the venue. They are stored as the UTC instants they stand
    ///  for, next to the zone they were read in — the pair every page needs to show the right time.</summary>
    [Fact]
    public async Task Admin_ProgrammeTimes_AreStoredAsUtcWithTheVenueZone()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Test Venue Clock",
            ["slug"] = "test-venue-clock",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "2030-01-05T19:30",
            ["endDate"] = "2030-01-05T21:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Colosseum south entrance"
        }));
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);

        var ev = Json(await _client.GetStringAsync("/api/v1/events/test-venue-clock")).RootElement;
        Assert.Equal("Europe/Rome", ev.GetProperty("timeZone").GetString());
        // 19:30 in Rome is one hour earlier in UTC in January (central European winter time). The trailing Z is
        // part of the contract: it is what makes a browser read the text as an instant and not as local time.
        Assert.Equal("2030-01-05T18:30:00Z", ev.GetProperty("startDate").GetString());
        Assert.Equal("2030-01-05T20:00:00Z", ev.GetProperty("endDate").GetString());

        // The edit form hands the times back as they were typed, so saving again does not shift them.
        var form = await _client.GetStringAsync($"/admin/events/{ev.GetProperty("id").GetString()}/edit");
        Assert.Contains("value=\"2030-01-05T19:30\"", form);
        Assert.Contains("value=\"2030-01-05T21:00\"", form);
    }

    /// <summary>A time zone nobody can interpret is refused before it reaches the database.</summary>
    [Fact]
    public async Task Admin_SaveProgramme_WithUnknownTimeZone_IsRejected()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);

        var token = await Http.TokenAsync(_client, "/admin/events/new");
        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Zone",
            ["slug"] = "broken-zone",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "2030-01-05T19:30",
            ["endDate"] = "2030-01-05T21:00",
            ["timeZone"] = "Mars/Olympus_Mons",
            ["venue"] = "Nowhere"
        }));

        // The form comes back with the message; nothing is stored.
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Choose the time zone of the venue", await resp.BodyAsync());
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    /// <summary>Each seeded programme's itinerary is written in the clock time of its venue: the group meets
    ///  up to an hour before the start and the last step ends no later than the end. That only holds when the
    ///  dates are true UTC instants stored next to the venue's zone — keeping the typed clock time as if it
    ///  were UTC shifts it by the zone's offset (seven hours at Angkor) and breaks this.</summary>
    [Fact]
    public async Task SeededProgrammes_MatchTheirItineraryAtTheVenue()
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

    /// <summary>"About us" carries the six sub-links the specification names, in its wording, each with content.</summary>
    [Fact]
    public async Task AboutUs_HasTheSixSpecifiedSubLinks()
    {
        var pages = Json(await _client.GetStringAsync("/api/v1/about")).RootElement.EnumerateArray().ToList();
        Assert.Equal(
            new[] { "What we do", "Our mission", "Our team", "Our achievements", "Our supporters", "Read About us" },
            pages.Select(page => page.GetProperty("title").GetString()).ToList());
        Assert.All(pages, page => Assert.False(string.IsNullOrWhiteSpace(page.GetProperty("content").GetString())));
    }

    /// <summary>Every site supplies what the "Heritage Site Link" and the USER task require a visitor to see:
    ///  site name, location, historical background, architecture and significance, and images.
    ///  Sites created by other tests (slug "test-…") carry no image, so the image rule is checked on the
    ///  seeded sites only.</summary>
    [Fact]
    public async Task EverySite_ExposesNameLocationBackgroundSignificanceAndImages()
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

    /// <summary>A user may raise a query; it is stored against that user and appears on their account.</summary>
    [Fact]
    public async Task User_CanRaiseQuery_FromTheAccountApi()
    {
        var email = UniqueEmail("asker");
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync(email)).StatusCode);

        // A subject no other test uses, so the query can be told apart from every other member's.
        const string subject = "Parking near the west gate";
        var sent = await _client.PostAsync("/api/v1/account/queries", new StringContent(
            $"{{\"subject\":\"{subject}\",\"message\":\"Is there parking near the west gate?\"}}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        var account = Json(await _client.GetStringAsync("/api/v1/account")).RootElement;
        var queries = account.GetProperty("queries").EnumerateArray().Select(query => query.GetProperty("subject").GetString()).ToList();
        Assert.Contains(subject, queries);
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
    public async Task Admin_InvalidObjectId_Returns404InsteadOf500()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        foreach (var path in new[]
        {
            "/admin/sites/not-a-id/edit",
            "/admin/events/not-a-id/edit",
            "/admin/events/not-a-id/interested"
        })
        {
            var resp = await _client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        }
    }

    [Fact]
    public async Task Admin_MembersPage_DisplaysMemberAddress()
    {
        var email = UniqueEmail("addr");
        var reg = await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Address Member\",\"email\":\"{email}\",\"password\":\"Password123\",\"address\":\"42 Museum Row, Oxford\",\"occupation\":\"Teacher\"}}",
            Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync("/admin/members");
        Assert.Contains("42 Museum Row, Oxford", html);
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

    private sealed class FailingEmailSender : IEmailSender
    {
        public Task<string> SendAsync(string to, string subject, string body) =>
            throw new IOException("Simulated email provider outage");
    }

    [Fact]
    public async Task Invite_WhenMailSenderFails_Returns503AndRecordsFailedStatus()
    {
        var member = await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync();
        var env = _factory.Services.GetRequiredService<EnvironmentConfig>();
        var service = new SitesService(_db, new FailingEmailSender(), env, NullLogger<SitesService>.Instance);
        var controller = new SitesApiController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, member.Id),
                        new Claim(ClaimTypes.Name, member.Name),
                        new Claim(ClaimTypes.Role, member.Role)
                    }, "Test"))
                }
            }
        };

        var recipient = $"failed-{Guid.NewGuid():N}@example.test";
        try
        {
            var action = await controller.Invite("petra", new SitesService.InviteRequest(recipient));
            var objectResult = Assert.IsType<ObjectResult>(action);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);

            var recorded = await _db.Invitations.Find(i => i.ToEmail == recipient).SingleOrDefaultAsync();
            Assert.NotNull(recorded);
            Assert.Equal("delivery-failed", recorded.Status);
        }
        finally
        {
            await _db.Invitations.DeleteManyAsync(i => i.ToEmail == recipient);
        }
    }

    [Fact]
    public async Task Admin_ContactMessage_CanBeDeleted()
    {
        var marker = $"msg-{Guid.NewGuid():N}";
        var message = new ContactMessage
        {
            Name = "Inbox Probe",
            Email = $"{marker}@example.test",
            Message = "Please check this contact message."
        };
        await _db.ContactMessages.InsertOneAsync(message);
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var token = await Http.TokenAsync(_client, "/admin/contact");
            var response = await _client.PostAsync($"/admin/contact/messages/{message.Id}/delete",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal(0, await _db.ContactMessages.CountDocumentsAsync(m => m.Id == message.Id));
        }
        finally
        {
            await _db.ContactMessages.DeleteManyAsync(m => m.Id == message.Id);
        }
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

    [Fact]
    public async Task SignIn_loads_the_shared_design_tokens()
    {
        var page = await _client.GetStringAsync("/auth/login");
        Assert.Contains("href=\"/brand/tokens.css\"", page);
        var css = await _client.GetStringAsync("/brand/tokens.css");
        Assert.Contains("--bg:", css);
        Assert.Contains("--ink-muted:", css);
        Assert.Contains("--topbar-padding:", css);
        Assert.Contains("--max-width:", css);
        Assert.Contains("--ease:", css);
        Assert.Contains("--motion-loading:", css);
        Assert.DoesNotContain("--color-", css);
        Assert.DoesNotContain("--ui-", css);
    }
}
