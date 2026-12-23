using System.Security.Claims;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;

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
    /// Signs the member in with their identity and the current password session stamp.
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
