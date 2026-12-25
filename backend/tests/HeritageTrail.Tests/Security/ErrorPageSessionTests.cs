using System.Security.Claims;
using HeritageTrail.Web.Hosting.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeritageTrail.Tests.Security;

/// <summary>With the database down, a signed-in member must reach the error page instead of a chain of redirects.</summary>
public sealed class ErrorPageSessionTests
{
    // No database is registered, so any attempt to ask it throws.
    private static CookieValidatePrincipalContext Request(string path)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        http.Request.Path = path;
        var member = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "test"));
        var scheme = new AuthenticationScheme("test", null, typeof(CookieAuthenticationHandler));
        return new(http, scheme, new CookieAuthenticationOptions(), new AuthenticationTicket(member, "test"));
    }

    [Theory]
    [InlineData("/error/500")]
    [InlineData("/error/404")]
    public async Task ErrorPage_DoesNotAskTheDatabase(string path)
    {
        var context = Request(path);
        await MemberSession.ValidateAsync(context);
        Assert.NotNull(context.Principal);
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/errors")]
    [InlineData("/admin/error/500")]
    public async Task EveryOtherPage_DoesAsk(string path) =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => MemberSession.ValidateAsync(Request(path)));
}
