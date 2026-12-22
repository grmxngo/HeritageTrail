using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Application.Media;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class AuditContractTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private static JsonDocument Contract(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "shared"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("Audit contract registry not found");
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "shared", "contracts", file)));
    }

    [Fact]
    public void Thumbnail_StaffPreview_FollowsSharedRules()
    {
        using var json = Contract("thumbnails.json");
        foreach (var item in json.RootElement.EnumerateObject())
            Assert.Equal(item.Value.GetString(), MediaPaths.Thumb(item.Name));
    }

    public static IEnumerable<object[]> AuditContracts(string page)
    {
        using var json = Contract("fields.json");
        return json.RootElement.EnumerateArray()
            .Where(c => c.GetProperty("page").GetString() == page)
            .Select(c => new object[] { c.GetProperty("field").GetString()!, c.GetProperty("max").GetInt32() }).ToArray();
    }

    [Theory]
    [MemberData(nameof(AuditContracts), "/contact")]
    public async Task SendContact_FieldLength_EnforcesContract(string field, int max)
    {
        foreach (var length in new[] { max - 1, max, max + 1 })
        {
            var marker = Guid.NewGuid().ToString("N");
            var email = marker + "@example.test";
            if (field == "email")
            {
                var domain = new string('d', length - marker.Length - 1 - 5);
                var labels = Enumerable.Range(0, (domain.Length + 59) / 60).Select(i => domain.Substring(i * 60, Math.Min(60, domain.Length - i * 60)));
                email = marker + "@" + string.Join(".", labels) + ".test";
                // Keep labels valid while preserving the exact boundary under test.
                email = email.Remove(marker.Length + 1, email.Length - length);
            }
            var body = new Dictionary<string, string> { ["operationId"] = Guid.NewGuid().ToString(), ["name"] = marker, ["email"] = email, ["message"] = marker };
            if (field != "email") body[field] = new string('x', length);
            try
            {
                var response = await _client.PostAsync("/api/v1/contact", new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
                Assert.Equal(length <= max ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal(length <= max ? 1 : 0, await _db.ContactMessages.CountDocumentsAsync(x => x.Email == email));
            }
            finally { await _db.ContactMessages.DeleteManyAsync(x => x.Email == email); }
        }
    }

    [Theory]
    [MemberData(nameof(AuditContracts), "/account")]
    public async Task CreateQuery_FieldLength_EnforcesContract(string field, int max)
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        foreach (var length in new[] { max - 1, max, max + 1 })
        {
            var marker = Guid.NewGuid().ToString("N");
            var subject = field == "subject" ? new string('x', length) : marker;
            var message = field == "message" ? new string('x', length) : marker;
            var filter = Builders<MemberQuery>.Filter.Eq(x => x.Subject, subject) & Builders<MemberQuery>.Filter.Eq(x => x.Message, message);
            try
            {
                var response = await _client.PostAsync("/api/v1/account/queries", new StringContent(JsonSerializer.Serialize(new { subject, message, operationId = Guid.NewGuid() }), Encoding.UTF8, "application/json"));
                Assert.Equal(length <= max ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal(length <= max ? 1 : 0, await _db.Queries.CountDocumentsAsync(filter));
            }
            finally { await _db.Queries.DeleteManyAsync(filter); }
        }
    }

    [Fact]
    public async Task Delete_ReferencedRecord_PreservesLinks()
    {
        var category = new Category { Name = "audit-" + Guid.NewGuid().ToString("N")[..12] };
        var site = new HeritageSite { Name = category.Name, Slug = category.Name, Category = category.Name };
        var programme = new Event { Title = category.Name, Slug = category.Name, SiteId = site.Id };
        try
        {
            await _db.Categories.InsertOneAsync(category);
            await _db.Sites.InsertOneAsync(site);
            await _db.Events.InsertOneAsync(programme);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            foreach (var (section, id) in new[] { ("categories", category.Id), ("sites", site.Id) })
            {
                var token = await Http.TokenAsync(_client, "/admin/" + section);
                var response = await _client.PostAsync($"/admin/{section}/{id}/delete", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                var html = await _client.GetStringAsync("/admin/" + section);
                Assert.Matches(new Regex("<[^>]*class=\"[^\"]*notice-error[^\"]*\"[^>]*role=\"alert\"[^>]*>[\\s\\S]*?Cannot delete", RegexOptions.IgnoreCase), html);
                Assert.Equal(1, await _db.Categories.CountDocumentsAsync(x => x.Id == category.Id));
                Assert.Equal(1, await _db.Sites.CountDocumentsAsync(x => x.Id == site.Id && x.Category == category.Name));
                Assert.Equal(1, await _db.Events.CountDocumentsAsync(x => x.Id == programme.Id && x.SiteId == site.Id));
            }
        }
        finally
        {
            await _db.Events.DeleteOneAsync(x => x.Id == programme.Id);
            await _db.Sites.DeleteOneAsync(x => x.Id == site.Id);
            await _db.Categories.DeleteOneAsync(x => x.Id == category.Id);
        }
    }

    [Theory]
    [InlineData("site")]
    [InlineData("event")]
    public async Task Delete_LinkedSiteOrEvent_KeepsPhotoAndClearsGalleryLink(string kind)
    {
        var slug = "audit-" + Guid.NewGuid().ToString("N");
        var site = new HeritageSite { Name = slug, Slug = slug };
        var programme = new Event { Title = slug, Slug = slug };
        var id = kind == "site" ? site.Id : programme.Id;
        var key = Guid.NewGuid().ToString("N") + ".webp";
        var image = TestAssetStore.BaseUrl + key;
        site.Images.Add(image);
        programme.PosterUrl = image;
        try
        {
            if (kind == "site") await _db.Sites.InsertOneAsync(site); else await _db.Events.InsertOneAsync(programme);
            _factory.Assets.Objects[image] = Encoding.UTF8.GetBytes(slug);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            async Task LinkPhoto()
            {
                var csrf = await Http.TokenAsync(_client, "/admin/gallery");
                using var response = await _client.PostAsync("/admin/gallery", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = csrf, ["caption"] = slug,
                    ["imageUrl"] = image, ["refTarget"] = $"{kind}:{id}"
                }));
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            }
            await LinkPhoto();
            var gallery = await _db.Gallery.Find(g => g.Caption == slug).SingleAsync();
            Assert.Equal(id, gallery.RefId);
            Assert.Equal(kind, gallery.RefType);
            var route = kind == "site" ? "/admin/sites" : "/admin/events";
            var token = await Http.TokenAsync(_client, route);
            await _client.PostAsync($"{route}/{id}/delete", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["revision"] = "0" }));
            var exists = kind == "site" ? await _db.Sites.CountDocumentsAsync(x => x.Id == id) > 0 : await _db.Events.CountDocumentsAsync(x => x.Id == id) > 0;
            var retained = await _db.Gallery.Find(x => x.Id == gallery.Id).FirstOrDefaultAsync();
            Assert.False(exists);
            Assert.NotNull(retained);
            Assert.Null(retained.RefId);
            Assert.Equal(image, retained.ImageUrl);
            Assert.Equal(slug, retained.Caption);
            Assert.True(_factory.Assets.Objects.ContainsKey(image));
            await LinkPhoto();
            Assert.Equal(1, await _db.Gallery.CountDocumentsAsync(g => g.Caption == slug));
            var removeToken = await Http.TokenAsync(_client, "/admin/gallery");
            using var removed = await _client.PostAsync($"/admin/gallery/{gallery.Id}/delete",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = removeToken }));
            Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
            Assert.False(_factory.Assets.Objects.ContainsKey(image));
        }
        finally
        {
            await _db.Gallery.DeleteManyAsync(x => x.Caption == slug);
            await _factory.Assets.DeleteAsync(image);
            await _db.Sites.DeleteOneAsync(x => x.Id == site.Id);
            await _db.Events.DeleteOneAsync(x => x.Id == programme.Id);
        }
    }

    [Fact]
    public async Task Save_InvalidForm_PreservesInput()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var marker = "audit-" + Guid.NewGuid().ToString("N");
        var before = await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/sites/new");
        var response = await _client.PostAsync("/admin/sites", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Input.Name"] = "", ["Input.Location"] = marker
        }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(marker, await response.Content.ReadAsStringAsync());
        Assert.Equal(before, await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty));
    }
}
