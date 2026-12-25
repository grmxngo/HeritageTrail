using System.Security.Claims;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using MongoDB.Driver;

namespace HeritageTrail.Web.Hosting.Authentication;

/// <summary>
/// Writes the sign-in cookie for a member or the admin.
/// </summary>
/// <remarks>
/// ASP.NET Core cookie authentication encrypts everything that goes into the cookie, so the browser only ever
/// holds an unreadable blob. On each request the middleware decrypts it and fills <c>User</c> with the claims
/// below, which is how [Authorize] and User.FindFirstValue(...) work. The cookie itself (name "heritagetrail.auth", HttpOnly,
/// SameSite=Lax) is configured once in ServiceRegistration.
/// </remarks>
public static class MemberSession
{
    public const string StampClaim = "session_stamp";

    /// <summary>
    /// Ends a session whose role or password has changed since, or whose account was locked or removed.
    /// The cookie itself stays valid for days, so every request asks the database.
    /// </summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        // The error page has to open while the database is down. It holds nothing private.
        if (context.Request.Path.StartsWithSegments("/error")) return;

        var db = context.HttpContext.RequestServices.GetRequiredService<IHeritageTrailDb>();
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = context.Principal?.FindFirstValue(ClaimTypes.Role);
        var stamp = context.Principal?.FindFirstValue(StampClaim);
        if (id is not null && await db.Users
                .Find(u => u.Id == id && u.Role == role && u.SessionStamp == stamp && u.LockedAt == null).AnyAsync()) return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Signs <paramref name="user"/> in. The cookie holds the member id, name, e-mail address, role and the
    /// session stamp, which changes with the password.
    /// </summary>
    public static Task SignInAsync(HttpContext context, User user)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role)
        };
        if (user.SessionStamp is not null) claims.Add(new Claim(StampClaim, user.SessionStamp));

        // IsPersistent = true makes the cookie survive a closed browser instead of expiring with the session.
        return context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true });
    }
}
