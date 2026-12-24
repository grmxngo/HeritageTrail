using HeritageTrail.Web.Configuration;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers;

/// <summary>
/// Logging out of the console (/auth/logout). Everybody logs in on the public site.
/// </summary>
public sealed class AuthController : Controller
{
    private readonly EnvironmentConfig _env;
    private string PublicSite => _env.PublicSiteUrl;

    /// <summary>The settings are supplied by dependency injection.</summary>
    public AuthController(EnvironmentConfig env) => _env = env;

    /// <summary>POST /auth/logout — clears the cookie and returns to the public home page.</summary>
    [HttpPost("/auth/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect(PublicSite);
    }
}
