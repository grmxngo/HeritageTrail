using System.Security.Claims;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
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
    private readonly PasswordService _passwords;
    private readonly AccountService _account;
    private readonly ProgrammeOperations _programmes;

    /// <summary>The services are supplied by dependency injection.</summary>
    public AuthApiController(AuthService auth, LoginThrottle throttle, PasswordService passwords,
        AccountService account, ProgrammeOperations programmes)
    {
        _auth = auth;
        _throttle = throttle;
        _passwords = passwords;
        _account = account;
        _programmes = programmes;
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

        if (PasswordService.Problem(body.Password) is { } problem)
            return BadRequest(new { error = problem });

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
        if (AuthService.LockMessage(user) is { } locked)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = locked });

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
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var session = id is null ? null : await _auth.SessionAsync(id);
        if (session is null) return Unauthorized(new { error = "Not signed in." });
        var hasNews = session.Role switch
        {
            DomainContracts.CoordinatorRole => await _programmes.HasNewsAsync(session.Id),
            DomainContracts.MemberRole => await _account.HasNewsAsync(session.Id),
            _ => false
        };
        return Ok(new { session.Id, session.Name, session.Email, session.Role, session.HasAvatar, session.ProfileVersion, hasNews });
    }

    /// <summary>Body of a "forgot password" request.</summary>
    public sealed record ForgotPasswordRequest(string? Email);

    /// <summary>Body of the form behind the link: the code from the mail and the new password.</summary>
    public sealed record ResetPasswordRequest(string? Code, string? Password);

    /// <summary>POST /api/v1/auth/forgot-password — sends a link. The answer never tells whether the account exists.</summary>
    [HttpPost("api/v1/auth/forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest? body)
    {
        if (!InputRules.IsEmail(body?.Email)) return BadRequest(new { error = "Enter a valid email address." });
        if (!_passwords.MailConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "We cannot send mail at the moment. Please write to us through the contact page." });
        if (!_throttle.TryBegin("forgot", HttpContext.Connection.RemoteIpAddress?.ToString())) return TooMany();

        await _passwords.SendLinkAsync(body!.Email!);
        return Ok(new { ok = true });
    }

    /// <summary>POST /api/v1/auth/reset-password — sets the new password and signs the member in.</summary>
    [HttpPost("api/v1/auth/reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest? body)
    {
        if (PasswordService.Problem(body?.Password) is { } problem) return BadRequest(new { error = problem });

        var user = await _passwords.ResetAsync(body!.Code ?? "", body.Password!);
        if (user is null)
            return BadRequest(new { error = "This link has expired or was already used. Ask for a new one." });
        await SignInAsync(user);
        return Ok(new { user.Id, user.Name, user.Email, user.Role });
    }

    private ObjectResult TooMany() => StatusCode(StatusCodes.Status429TooManyRequests,
        new { error = "Too many attempts. Try again in five minutes." });

    /// <summary>Writes the sign-in cookie for <paramref name="user"/> (see MemberSession).</summary>
    private Task SignInAsync(User user) => MemberSession.SignInAsync(HttpContext, user);
}
