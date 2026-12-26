using Microsoft.Extensions.DependencyInjection;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Content;
using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class ContentTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task ReadContent_PublicPages_MatchesStoredData()
    {
        using var about = Json(await _client.GetStringAsync("/api/v1/about"));
        var pages = about.RootElement.EnumerateArray().ToArray();
        Assert.Equal(6, pages.Length);
        foreach (var page in pages)
        {
            var slug = page.GetProperty("slug").GetString();
            using var detail = Json(await _client.GetStringAsync("/api/v1/about/" + slug));
            Assert.Equal(page.GetRawText(), detail.RootElement.GetRawText());
            var path = page.GetProperty("heroImage").GetString()!;
            if (path.StartsWith("/brand/"))
            {
                using var image = await _client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            }
            else Assert.Matches("^/images/(about|sites|events)/", path);
            // Pictures named inside the text must exist too.
            foreach (var (title, address) in AboutText.Pictures(page.GetProperty("content").GetString()!))
            {
                if (!address.StartsWith("/brand/")) { Assert.Contains(address, _factory.Services.GetRequiredService<PublicationMedia>().Photos); continue; }
                using var picture = await _client.GetAsync(address);
                Assert.True(picture.IsSuccessStatusCode, title);
            }
        }
        using var missing = await _client.GetAsync("/api/v1/about/unknown");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var categories = Json(await _client.GetStringAsync("/api/v1/categories"));
        var names = categories.RootElement.EnumerateArray().Select(c => c.GetProperty("name").GetString());
        Assert.Equal((await _db.Categories.Find(_ => true).ToListAsync()).Select(c => c.Name).Order(), names.Order());
    }

    [Theory]
    [InlineData("refType=site")]
    [InlineData("refType=event&refId=invalid")]
    [InlineData("refType=other&refId=000000000000000000000001")]
    public async Task SaveGallery_InvalidReference_RejectsRequest(string query)
    {
        using var result = await _client.GetAsync("/api/v1/gallery/related?" + query);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task ReadGallery_UnassignedPhoto_PreservesMissingLink()
    {
        var site = await _db.Sites.Find(s => s.Slug == "petra").SingleAsync();
        var ev = await _db.Events.Find(_ => true).FirstAsync();
        GalleryItem[] photos =
        [
            new() { RefType = "site", RefId = site.Id },
            new() { RefType = "event", RefId = ev.Id },
            new() { RefType = "site", ImageUrl = "/images/sites/petra/img0.jpg" },
            new() { RefType = "site", ImageUrl = "/images/sites/unknown/img0.jpg" }
        ];
        var ids = photos.Select(g => g.Id).ToArray();
        try
        {
            await _db.Gallery.InsertManyAsync(photos);
            using var response = Json(await _client.GetStringAsync("/api/v1/gallery"));
            var items = response.RootElement.EnumerateArray().ToDictionary(i => i.GetProperty("id").GetString()!);
            Assert.Equal("/sites/petra", items[ids[0]].GetProperty("refUrl").GetString());
            Assert.Equal(site.Name, items[ids[0]].GetProperty("refTitle").GetString());
            Assert.False(items[ids[2]].TryGetProperty("refUrl", out var inferred) && inferred.GetString() != null);
            Assert.Equal("/events/" + ev.Slug, items[ids[1]].GetProperty("refUrl").GetString());
            Assert.Equal(ev.Title, items[ids[1]].GetProperty("refTitle").GetString());
            Assert.False(items[ids[3]].TryGetProperty("refUrl", out var url) && url.GetString() != null);
        }
        finally { await _db.Gallery.DeleteManyAsync(g => ids.Contains(g.Id)); }
    }

    [Theory]
    [InlineData("", "valid@example.test")]
    [InlineData("Visitor centre", "invalid")]
    public async Task SaveContact_InvalidInput_PreservesPublicDetails(string address, string email)
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _client.GetStringAsync("/api/v1/contact");
        var token = await Http.TokenAsync(_client, "/admin/contact/details");
        using var response = await _client.PostAsync("/admin/contact", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["phone"] = "", ["note"] = "", ["address"] = address, ["email"] = email
        }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rejected = await response.BodyAsync();
        Assert.Contains("role=\"alert\"", rejected);
        Assert.Contains(email, rejected);
        Assert.Equal(before, await _client.GetStringAsync("/api/v1/contact"));
    }

    [Fact]
    public async Task SaveContact_StaleForm_PreventsOverwriteAndDuplicate()
    {
        const string path = "/admin/contact/details";
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var original = await _db.ContactInfos.Find(_ => true).SingleAsync();
        var token = await Http.TokenAsync(_client, path);
        Task<HttpResponseMessage> Save(string address) => _client.PostAsync("/admin/contact", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["revision"] = "0",
                ["phone"] = "", ["note"] = "", ["address"] = address, ["email"] = "office@example.test"
            }));
        try
        {
            using var partial = await _client.PostAsync("/admin/contact", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["revision"] = "0", ["address"] = "Incomplete office",
                ["email"] = "office@example.test", ["phone"] = ""
            }));
            Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
            Assert.Equal(original.Note, (await _db.ContactInfos.Find(_ => true).SingleAsync()).Note);
            Assert.Equal(HttpStatusCode.Redirect, (await Save("New office")).StatusCode);
            using var stale = await Save("Old draft");
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Contains("Old draft", await stale.BodyAsync());
            Assert.Equal("New office", (await _db.ContactInfos.Find(_ => true).SingleAsync()).Address);
        }
        finally
        {
            await _db.ContactInfos.ReplaceOneAsync(x => x.Id == original.Id, original);
        }
    }

    [Fact]
    public async Task SaveAbout_ValidEdit_UpdatesPublicPage()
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
                ["revision"] = "0", ["Page.Title"] = "Our work " + marker,
                ["Page.Content"] = "Public update " + marker,
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            using var visitor = _factory.NewClient();
            var pages = await visitor.GetStringAsync("/api/v1/about");
            Assert.Contains("Our work " + marker, pages);
            Assert.Contains("Public update " + marker, pages);
            using var stale = await _client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await Http.TokenAsync(_client, path),
                ["revision"] = "0", ["Page.Title"] = "Old tab", ["Page.Content"] = "Unsaved draft"
            }));
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Contains("Unsaved draft", await stale.BodyAsync());
            Assert.Equal(pages, await visitor.GetStringAsync("/api/v1/about"));
        }
        finally
        {
            await _db.AboutPages.ReplaceOneAsync(x => x.Id == original.Id, original);
        }
    }

    [Fact]
    public async Task ContactMessage_Handled_MovesBelowTheWaitingOnes_AndCanBeUndone()
    {
        var marker = Guid.NewGuid().ToString("N");
        ContactMessage Message(string name, int daysAgo) =>
            new() { Name = name + marker, Email = marker + "@example.test", Message = "Hello", CreatedAt = DateTime.UtcNow.AddDays(-daysAgo) };
        var (oldest, newest) = (Message("oldest", 3), Message("newest", 1));
        await _db.ContactMessages.InsertManyAsync([newest, oldest]);
        try
        {
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            var waiting = await _db.ContactMessages.CountDocumentsAsync(m => m.HandledAt == null);
            async Task<bool> OldestFirst()
            {
                var page = await _client.GetStringAsync("/admin/contact");
                return page.IndexOf(oldest.Name, StringComparison.Ordinal) < page.IndexOf(newest.Name, StringComparison.Ordinal);
            }
            async Task Mark(string handled) => await _client.PostAsync($"/admin/contact/messages/{oldest.Id}/handled",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = await Http.TokenAsync(_client, "/admin/contact"), ["handled"] = handled
                }));
            Task<DateTime?> Handled() => _db.ContactMessages.Find(m => m.Id == oldest.Id).Project(m => m.HandledAt).SingleAsync();

            Assert.True(await OldestFirst());
            await Mark("true");
            var first = await Handled();
            Assert.NotNull(first);
            Assert.False(await OldestFirst());
            Assert.Equal(waiting - 1, await _db.ContactMessages.CountDocumentsAsync(m => m.HandledAt == null));
            await Mark("true");
            Assert.Equal(first, await Handled());
            await Mark("false");
            Assert.Null(await Handled());
            Assert.True(await OldestFirst());
        }
        finally { await _db.ContactMessages.DeleteManyAsync(m => m.Email == marker + "@example.test"); }
    }

    [Fact]
    public async Task DeleteContactMessage_Admin_RemovesMessage()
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
}
