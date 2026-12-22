using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Common;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class SignInTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData("/admin/sites", "/admin/sites")]
    [InlineData("/admin/events?x=1", "/admin/events?x=1")]
    [InlineData("", "/admin")]
    [InlineData("https://evil.example", "/admin")]
    [InlineData("//evil.example", "/admin")]
    [InlineData("/\\evil.example", "/admin")]
    [InlineData("http:evil.example", "/admin")]
    [InlineData("javascript:alert(1)", "/admin")]
    [InlineData("evil.example", "/admin")]
    [InlineData("\t//evil.example", "/admin")]
    public async Task StaffLogin_ReturnAddress_NeverLeavesTheConsole(string returnUrl, string destination)
    {
        using var client = _factory.NewPeer();
        using var response = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await Http.TokenAsync(client, "/auth/login"),
            ["email"] = TestAppFactory.AdminEmail, ["password"] = TestAppFactory.AdminPassword, ["returnUrl"] = returnUrl
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(destination, response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("nobody@example.test", "Password123")]
    [InlineData(TestAppFactory.MemberEmail, "wrong password")]
    [InlineData(TestAppFactory.MemberEmail, "")]
    [InlineData("", "")]
    [InlineData("{\"$ne\":null}", "{\"$ne\":null}")]
    [InlineData("' OR 1=1 --", "x")]
    [InlineData(".*", ".*")]
    public async Task Login_WrongCredentials_GiveOneIdenticalAnswer(string email, string password)
    {
        using var client = _factory.NewPeer();
        using var api = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
        Assert.Equal("{\"error\":\"Invalid email or password.\"}", await api.BodyAsync());
        Assert.False(api.Headers.Contains("Set-Cookie"));

        using var form = await Http.LoginAsync(client, email, password);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        Assert.Contains("Invalid email or password.", await form.BodyAsync());
    }

    [Theory]
    [InlineData("{\"email\":{\"$ne\":null},\"password\":{\"$ne\":null}}")]
    [InlineData("{\"email\":[\"a\"],\"password\":\"b\"}")]
    [InlineData("{\"email\":1,\"password\":2}")]
    [InlineData("{broken")]
    [InlineData("[]")]
    public async Task Login_WrongJsonShape_IsABadRequest(string body)
    {
        using var client = _factory.NewPeer();
        using var response = await client.PostAsync("/api/v1/auth/login",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_ThenLogout_EndsTheSession()
    {
        using var client = _factory.NewPeer();
        using var login = await HttpApi.LoginAsync(client, TestAppFactory.MemberEmail.ToUpperInvariant(), TestAppFactory.MemberPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("heritagetrail.auth="));
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        var me = Json(await client.GetStringAsync("/api/v1/auth/me")).RootElement;
        Assert.Equal(DomainContracts.MemberRole, me.GetProperty("role").GetString());

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task StaffLogout_ClearsTheCookieAndOpensTheWebsite()
    {
        using var client = _factory.NewPeer();
        await Http.LoginAsync(client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        using var response = await client.PostAsync("/auth/logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await Http.TokenAsync(client, "/admin/categories")
        }));
        Assert.Equal("http://127.0.0.1:3200", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task Register_ExtraRoleField_NeverCreatesAnAdministrator()
    {
        using var client = _factory.NewPeer();
        var email = UniqueEmail();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            name = "Curious", email, password = "Password123", occupation = "Student", role = "admin", id = "1"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await _db.Users.Find(u => u.Email == email).SingleAsync();
        Assert.Equal(DomainContracts.MemberRole, saved.Role);
        Assert.NotEqual("Password123", saved.PasswordHash);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task Register_SameAddressInAnotherCase_IsAConflict()
    {
        using var client = _factory.NewPeer();
        var email = UniqueEmail();
        object Body(string address) => new { name = "A", email = address, password = "Password123", occupation = "Student" };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/register", Body(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/auth/register", Body(email.ToUpperInvariant()))).StatusCode);
        Assert.Equal(1, await _db.Users.CountDocumentsAsync(u => u.Email == email));
    }
}
