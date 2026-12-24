using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Hosting.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Account API for the signed-in member's Account page. The whole controller requires a valid sign-in cookie:
/// without one, every action answers 401 (configured in ServiceRegistration).
/// </summary>
[ApiController]
[Authorize]
public sealed class AccountApiController : ApiControllerBase
{
    private readonly AccountService _service;

    public AccountApiController(AccountService service) => _service = service;

    /// <summary>GET /api/v1/account — the member's programme interests, queries and invitations.</summary>
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [HttpGet("api/v1/account")]
    public async Task<IActionResult> Index([FromQuery] DateTimeOffset? since) =>
        Respond(await _service.Index(MemberId, since?.UtcDateTime));

    [HttpGet("api/v1/account/avatar/{id}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Avatar(string id)
    {
        if (id != MemberId) return NotFound();
        var bytes = await _service.AvatarAsync(MemberId);
        return bytes is null ? NotFound() : File(bytes, "image/webp");
    }

    public sealed record AvatarRequest(string ExpectedEmail, long? ProfileVersion, string ActionType, IFormFile? Photo);

    [HttpPost("api/v1/account/avatar")]
    [RequestSizeLimit(AssetRules.MaxBytes + 65536)]
    public async Task<IActionResult> Avatar([FromForm] AvatarRequest body)
    {
        var (expectedEmail, profileVersion, actionType, photo) = body;
        if (profileVersion is null or < 0 || actionType is not ("upload" or "remove")
            || (actionType == "upload") != (photo is not null))
            return BadRequest(new { error = "Select a photo or explicitly choose to remove it." });
        if (expectedEmail != User.FindFirstValue(ClaimTypes.Email))
            return Conflict(new { error = "Your signed-in account changed. Reload before continuing." });
        byte[]? bytes = null;
        if (photo is not null)
        {
            var (image, error) = await AssetRules.PrepareAsync(photo, avatar: true);
            if (image is null) return BadRequest(new { error });
            bytes = image.Bytes;
        }
        var saved = await _service.SaveAvatarAsync(MemberId, User.FindFirstValue(MemberSession.StampClaim),
            expectedEmail, profileVersion.Value, bytes);
        if (!saved) return Conflict(new { error = "Your profile changed. Reload before saving this photo." });
        return Ok(new { ok = true });
    }

    [HttpPost("api/v1/account/profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] AccountService.ProfileRequest? body)
    {
        if (body is null || string.IsNullOrWhiteSpace(body.Name) || string.IsNullOrWhiteSpace(body.Occupation)
            || body.ProfileVersion is null or < 0)
            return BadRequest(new { error = "Name, occupation and the current profile version are required." });
        if (body.Name.Length > FieldLimits.Max("/register", "name") ||
            body.Occupation.Length > FieldLimits.Max("/register", "occupation") ||
            body.Phone?.Length > FieldLimits.Max("/register", "phone") ||
            body.Address?.Length > FieldLimits.Max("/register", "address") ||
            body.Organization?.Length > FieldLimits.Max("/register", "organization"))
            return BadRequest(new { error = "One or more account fields exceed the allowed length." });
        var updated = await _service.UpdateProfileAsync(MemberId, User.FindFirstValue(MemberSession.StampClaim), body);
        if (updated is null) return Conflict(new { error = "Account details changed. Reload and review before saving." });
        await MemberSession.SignInAsync(HttpContext, updated);
        return Ok(new { ok = true });
    }

    public sealed record PasswordRequest(string CurrentPassword, string NewPassword, string ExpectedEmail);

    [HttpPost("api/v1/account/password")]
    public async Task<IActionResult> ChangePassword([FromBody] PasswordRequest? body,
        [FromServices] AuthService auth, [FromServices] LoginThrottle throttle)
    {
        if (body is null || string.IsNullOrWhiteSpace(body.CurrentPassword) ||
            string.IsNullOrWhiteSpace(body.NewPassword) || body.NewPassword.Length < 8 ||
            body.CurrentPassword.Length > FieldLimits.Max("/login", "password") ||
            body.NewPassword.Length > FieldLimits.Max("/register", "password") || body.CurrentPassword == body.NewPassword)
            return BadRequest(new { error = "Choose a different password of at least eight characters." });
        var email = User.FindFirstValue(ClaimTypes.Email);
        if (email is null || body.ExpectedEmail != email)
            return Conflict(new { error = "Your signed-in account changed. Reload before continuing." });

        var address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!throttle.TryBegin(email, address))
            return StatusCode(429, new { error = "Too many failed attempts. Try again in five minutes." });
        var verified = await auth.ValidateAsync(email, body.CurrentPassword);
        if (verified is null || verified.Id != MemberId || verified.SessionStamp != User.FindFirstValue(MemberSession.StampClaim))
            return BadRequest(new { error = "The current password is incorrect." });
        throttle.Succeeded(email, address);
        var updated = await auth.ChangePasswordAsync(verified, body.NewPassword);
        if (updated is null) return Conflict(new { error = "Your password changed. Sign in again." });
        await MemberSession.SignInAsync(HttpContext, updated);
        return Ok(new { ok = true });
    }

    /// <summary>POST /api/v1/account/queries — "raise a query": store a question for the admin.</summary>
    [HttpPost("api/v1/account/queries")]
    public async Task<IActionResult> CreateQuery([FromBody] AccountService.QueryRequest? body) =>
        Respond(await _service.CreateQuery(body, MemberId));
}
