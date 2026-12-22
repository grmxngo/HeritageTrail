using System.Security.Claims;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Hosting.Authentication;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Member authentication endpoints for the public website (register, login, logout, current user).
/// </summary>
[ApiController]
public sealed class AuthApiController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly LoginThrottle _throttle;

    public AuthApiController(AuthService auth, LoginThrottle throttle)
    {
        _auth = auth;
        _throttle = throttle;
    }

    /// <summary>Body of a registration request: personal details and occupation.</summary>
    public sealed record RegisterRequest(
        string Name, string Email, string Password,
        string? Phone, string? Address, string? Occupation, string? Organization);

    /// <summary>Body of a log-in request.</summary>
    public sealed record LoginRequest(string Email, string Password);

    /// <summary>POST /api/v1/auth/register — creates a member account and signs the new member in.</summary>
    [HttpPost("api/v1/auth/register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest? body)
    {
        if (body is null ||
            string.IsNullOrWhiteSpace(body.Name) || string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Password))
            return BadRequest(new { error = "Name, email and password are required." });

        var occupation = body.Occupation?.Trim();
        if (string.IsNullOrWhiteSpace(occupation))
            return BadRequest(new { error = "Occupation is required." });

        if (!InputRules.IsEmail(body.Email))
            return BadRequest(new { error = "Enter a valid email address." });

        if (body.Name.Length > FieldLimits.Max("/register", "name") ||
            body.Password.Length > FieldLimits.Max("/register", "password") ||
            body.Phone?.Length > FieldLimits.Max("/register", "phone") ||
            body.Address?.Length > FieldLimits.Max("/register", "address") ||
            occupation.Length > FieldLimits.Max("/register", "occupation") ||
            body.Organization?.Length > FieldLimits.Max("/register", "organization"))
            return BadRequest(new { error = "One or more account fields exceed the allowed length." });

        if (body.Password.Length < 8)
            return BadRequest(new { error = "Password must be at least 8 characters." });

        var (user, error) = await _auth.RegisterAsync(
            body.Name, body.Email, body.Password, body.Phone, body.Address, occupation, body.Organization);
        if (user is null) return Conflict(new { error });

        await SignInAsync(user);
        return Ok(new { user.Id, user.Name, user.Email, user.Role });
    }

    /// <summary>POST /api/v1/auth/login — checks the credentials and signs the member in.</summary>
    [HttpPost("api/v1/auth/login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest? body)
    {
        var email = body?.Email ?? "";
        var address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!_throttle.TryBegin(email, address))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Too many failed attempts. Try again in five minutes." });

        var user = await _auth.ValidateAsync(email, body?.Password ?? "");
        if (user is null) return Unauthorized(new { error = "Invalid email or password." });
        _throttle.Succeeded(email, address);

        await SignInAsync(user);
        return Ok(new { user.Id, user.Name, user.Email, user.Role });
    }

    /// <summary>POST /api/v1/auth/logout — clears the sign-in cookie.</summary>
    [HttpPost("api/v1/auth/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { ok = true });
    }

    /// <summary>GET /api/v1/auth/me — the signed-in member, or 401 when nobody is signed in.</summary>
    [HttpGet("api/v1/auth/me")]
    public IActionResult Me()
    {
        // The cookie middleware has already decrypted the cookie; the claims are simply read from it.
        if (User.Identity?.IsAuthenticated != true) return Unauthorized(new { error = "Not signed in." });
        return Ok(new
        {
            Id = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Name = User.FindFirstValue(ClaimTypes.Name),
            Email = User.FindFirstValue(ClaimTypes.Email),
            Role = User.FindFirstValue(ClaimTypes.Role)
        });
    }

    /// <summary>Writes the sign-in cookie for <paramref name="user"/> (see MemberSession).</summary>
    private Task SignInAsync(User user) => MemberSession.SignInAsync(HttpContext, user);
}
