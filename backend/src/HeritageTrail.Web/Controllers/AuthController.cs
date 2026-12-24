using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Hosting.Authentication;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers;

/// <summary>
/// Cookie-based authentication for the admin console (/auth/login, /auth/logout).
/// </summary>
public sealed class AuthController : Controller
{
    private readonly AuthService _auth;
    private readonly LoginThrottle _throttle;
    private readonly EnvironmentConfig _env;
    private string PublicSite => _env.PublicSiteUrl;

    /// <summary>The services are supplied by dependency injection.</summary>
    public AuthController(AuthService auth, LoginThrottle throttle, EnvironmentConfig env)
    {
        _auth = auth;
        _throttle = throttle;
        _env = env;
    }

    /// <summary>GET /auth/login — the sign-in form. returnUrl is the admin page the visitor was sent away from.</summary>
    [HttpGet("/auth/login")]
    public IActionResult Login(string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    /// <summary>POST /auth/login — checks the credentials and writes the sign-in cookie.</summary>
    [HttpPost("/auth/login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string? email, string? password, string? returnUrl)
    {
        // The form keeps its destination when it is shown again after a mistake.
        ViewData["ReturnUrl"] = returnUrl;
        var address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!_throttle.TryBegin(email ?? "", address))
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            ViewData["Error"] = "Too many failed attempts. Try again in five minutes.";
            return View();
        }

        // 1. Check the credentials. One message for "unknown address" and "wrong password".
        var user = await _auth.ValidateAsync(email ?? "", password ?? "");
        if (user is null)
        {
            ViewData["Error"] = "Invalid email or password.";
            return View();
        }
        _throttle.Succeeded(email ?? "", address);
        if (AuthService.LockMessage(user) is { } locked)
        {
            ViewData["Error"] = locked;
            return View();
        }

        // 2. Write the cookie.
        await MemberSession.SignInAsync(HttpContext, user);

        // 3. An admin goes to the page that was asked for (only when it is a local address, so the redirect
        //    cannot be abused to send people to another site), otherwise to the dashboard. Coordinators have their own queue.
        if (user.Role == DomainContracts.AdminRole)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
            return Redirect("/admin");
        }
        if (user.Role == DomainContracts.CoordinatorRole) return Redirect("/coordinator");
        return Redirect($"{PublicSite}/account");
    }

    /// <summary>POST /auth/logout — clears the cookie and returns to the public home page.</summary>
    [HttpPost("/auth/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect(PublicSite);
    }
}
