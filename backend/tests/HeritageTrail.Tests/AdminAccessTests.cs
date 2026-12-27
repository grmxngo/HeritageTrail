using System.Net;
using System.Text;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class AdminAccessTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData("/admin")]
    [InlineData("/coordinator")]
    public async Task WebPortal_UsesLocalDestinationsWithoutExposingTheApiHost(string path)
    {
        _client.DefaultRequestHeaders.Add("X-Forwarded-Host", "web.example.test");
        var guest = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);
        Assert.Equal("/login?next=" + Uri.EscapeDataString(path), guest.Headers.Location?.OriginalString);

        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var member = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, member.StatusCode);
        Assert.Equal("/account", member.Headers.Location?.OriginalString);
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
    [InlineData("/admin/contact/details")]
    public async Task AdminPage_Admin_ResolvesView(string path)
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
    [InlineData("/admin/contact/details")]
    public async Task AdminPage_Member_RejectsEverySection(string path)
    {
        await Http.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("http://127.0.0.1:3200/account", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task AdminPage_Guest_RedirectsToLogin()
    {
        var resp = await _client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/login?next=", resp.Headers.Location?.ToString());
    }

    [Fact]
    public async Task AdminPage_NonAdmin_DeniesAccess()
    {
        await Http.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var resp = await _client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/account", resp.Headers.Location?.ToString());
    }

    [Fact]
    public async Task FlashMessage_IsProtectedAndShownOnce()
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

        // MVC may send an expired cookie even when there is no message.
        var plain = await _client.GetAsync("/admin/members");
        Assert.DoesNotContain("already exists", await plain.BodyAsync());
    }

    private static string SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? string.Join(" ", values) : "";

    [Fact]
    public async Task MembersPage_Admin_HidesPasswordHashes()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var html = await _client.GetStringAsync("/admin/members");
        Assert.DoesNotContain("PasswordHash", html);
        Assert.DoesNotContain("AQAAAA", html);
    }

    [Fact]
    public async Task LocationsPage_Guest_RedirectsToLogin()
    {
        var resp = await _client.GetAsync("/admin/locations");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/login?next=", resp.Headers.Location?.ToString());
    }

    [Fact]
    public async Task AdminPage_InvalidObjectId_Returns404()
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
    public async Task MemberPage_Admin_ShowsAddress()
    {
        var email = UniqueEmail("addr");
        var reg = await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Address Member\",\"email\":\"{email}\",\"password\":\"Password123\",\"address\":\"42 Museum Row, Oxford\",\"occupation\":\"Teacher\"}}",
            Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var member = await _db.Users.Find(u => u.Email == email).SingleAsync();
        Assert.Contains($"/admin/members/{member.Id}", await _client.GetStringAsync("/admin/members"));
        Assert.Contains("42 Museum Row, Oxford", await _client.GetStringAsync("/admin/members/" + member.Id));
    }

    [Fact]
    public async Task ConsolePage_IncludesDesignTokens()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var page = await _client.GetStringAsync("/admin");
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
