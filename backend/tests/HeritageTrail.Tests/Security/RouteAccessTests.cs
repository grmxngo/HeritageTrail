using System.Net;
using System.Reflection;
using HeritageTrail.Web.Controllers.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>
/// Reads the routes from the controllers themselves, so a new admin action is tested the moment it exists,
/// even if its author forgets to protect it.
/// </summary>
[Collection(nameof(IntegrationTest))]
public sealed class RouteAccessTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string AnyId = "0123456789abcdef01234567";

    private static IEnumerable<(Type Controller, MethodInfo Action, string Method, string Path)> Routes() =>
        from controller in typeof(AdminControllerBase).Assembly.GetTypes()
        where typeof(ControllerBase).IsAssignableFrom(controller) && !controller.IsAbstract
        from action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        from verb in action.GetCustomAttributes<HttpMethodAttribute>()
        let prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template
        let path = "/" + string.Join('/', new[] { prefix, verb.Template }.Where(part => !string.IsNullOrEmpty(part))).TrimStart('/')
        select (controller, action, verb.HttpMethods.Single(), path.Replace("{id}", AnyId).Replace("{slug}", "petra"));

    public static TheoryData<string, string> AdminRoutes() => Select(r => typeof(AdminControllerBase).IsAssignableFrom(r.Controller));
    public static TheoryData<string, string> AdminWrites() =>
        Select(r => typeof(AdminControllerBase).IsAssignableFrom(r.Controller) && r.Method == "POST");
    public static TheoryData<string, string> MemberRoutes() => Select(r => r.Path.StartsWith("/api/") &&
        (r.Controller.GetCustomAttribute<AuthorizeAttribute>() ?? r.Action.GetCustomAttribute<AuthorizeAttribute>()) is not null);
    public static TheoryData<string, string> ApiWrites() => Select(r => r.Path.StartsWith("/api/") && r.Method == "POST");
    public static TheoryData<string, string> PublicReads() => Select(r => r.Path.StartsWith("/api/") && r.Method == "GET" &&
        (r.Controller.GetCustomAttribute<AuthorizeAttribute>() ?? r.Action.GetCustomAttribute<AuthorizeAttribute>()) is null);

    private static TheoryData<string, string> Select(Func<(Type Controller, MethodInfo Action, string Method, string Path), bool> include)
    {
        var rows = new TheoryData<string, string>();
        foreach (var route in Routes().Where(include).OrderBy(r => r.Path).ThenBy(r => r.Method)) rows.Add(route.Method, route.Path);
        return rows;
    }

    private static HttpRequestMessage Request(string method, string path) => new(new HttpMethod(method), path)
    {
        Content = method == "POST"
            ? path.StartsWith("/api/") ? new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
                : new FormUrlEncodedContent([])
            : null
    };

    private static void AssertSentToLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login", response.Headers.Location!.AbsolutePath);
    }

    private static void AssertSentHome(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account", response.Headers.Location!.AbsolutePath);
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoute_Guest_IsSentToLogin(string method, string path)
    {
        using var guest = _factory.NewPeer();
        AssertSentToLogin(await guest.SendAsync(Request(method, path)));
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoute_SignedInMember_IsSentHome(string method, string path) =>
        AssertSentHome(await (await _factory.MemberAsync()).SendAsync(Request(method, path)));

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoute_ForgedCookie_IsSentToLogin(string method, string path)
    {
        using var guest = _factory.NewPeer();
        using var request = Request(method, path);
        request.Headers.Add("Cookie", "heritagetrail.auth=CfDJ8forged; role=admin");
        AssertSentToLogin(await guest.SendAsync(request));
    }

    [Theory]
    [MemberData(nameof(AdminWrites))]
    public async Task AdminWrite_WithoutFormToken_IsRefusedEvenForStaff(string method, string path) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await (await _factory.AdminAsync()).SendAsync(Request(method, path))).StatusCode);

    [Theory]
    [MemberData(nameof(MemberRoutes))]
    public async Task MemberRoute_Guest_Gets401AsJson(string method, string path)
    {
        using var guest = _factory.NewPeer();
        using var response = await guest.SendAsync(Request(method, path));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Sign in required.", Json(await response.BodyAsync()).RootElement.GetProperty("error").GetString());
    }

    [Theory]
    [MemberData(nameof(ApiWrites))]
    public async Task ApiWrite_ForeignPage_IsRefusedForASignedInMember(string method, string path)
    {
        var member = await _factory.MemberAsync();
        foreach (var origin in new[]
                 {
                     "https://evil.example", "null", "http://127.0.0.1:3201", "https://127.0.0.1:3200",
                     "http://127.0.0.1:3200.evil.example", "http://localhost.evil.example"
                 })
        {
            using var request = Request(method, path);
            request.Headers.Add("Origin", origin);
            using var response = await member.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{origin} got {response.StatusCode}");
        }
        using var hidden = Request(method, path);
        hidden.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.SendAsync(hidden)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(ApiWrites))]
    public async Task ApiWrite_OwnWebsite_ReachesTheAction(string method, string path)
    {
        using var visitor = _factory.NewPeer();
        using var request = Request(method, path);
        request.Headers.Add("Origin", "http://127.0.0.1:3200");
        using var response = await visitor.SendAsync(request);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((int)response.StatusCode < 500);
    }

    [Theory]
    [MemberData(nameof(PublicReads))]
    public async Task PublicRead_Guest_SendsSafeHeadersAndNoSession(string method, string path)
    {
        using var guest = _factory.NewPeer();
        using var response = await guest.SendAsync(Request(method, path));
        Assert.True((int)response.StatusCode < 500);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.DoesNotContain("passwordHash", await response.BodyAsync(), StringComparison.OrdinalIgnoreCase);
    }
}
