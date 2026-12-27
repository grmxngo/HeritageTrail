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
        if (body is null || InputRules.IsBlank(body.Name) || InputRules.IsBlank(body.Occupation)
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

    public sealed record VerificationRequest(string ExpectedEmail, string? Code);

    [HttpPost("api/v1/account/verification/{actionType}")]
    [Authorize(Roles = DomainContracts.MemberRole)]
    public async Task<IActionResult> VerifyEmail(string actionType, [FromBody] VerificationRequest request,
        [FromServices] EmailChangeService service, [FromServices] LoginThrottle throttle)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        if (email is null || request.ExpectedEmail != email)
            return Conflict(new { error = "Your account changed. Reload before continuing." });
        var stamp = User.FindFirstValue(MemberSession.StampClaim);
        if (actionType == "send")
        {
            if (!throttle.TryBegin("verify-email", VisitorAddress.Of(HttpContext)))
                return StatusCode(429, new { error = "Too many requests. Try again in five minutes." });
            return await service.RequestVerificationAsync(MemberId, email, stamp) switch
            {
                200 => Ok(new { ok = true }),
                429 => StatusCode(429, new { error = "Check your inbox or wait five minutes before requesting another code." }),
                _ => StatusCode(503, new { error = "Email verification is unavailable. Your account is still usable. Try again later." })
            };
        }
        if (actionType != "confirm" || request.Code is not { Length: 8 } || !request.Code.All(char.IsAsciiDigit))
            return BadRequest(new { error = "Enter the eight digits from your email." });
        if (!await service.VerifyAsync(MemberId, email, stamp, request.Code))
            return BadRequest(new { error = "Invalid or expired code. Check your newest email or request a new code." });
        return Ok(new { ok = true });
    }

    public sealed record EmailRequest(string ExpectedEmail, string? NewEmail, string? CurrentPassword,
        string? CurrentCode, string? NewCode);

    [HttpPost("api/v1/account/email/{actionType}")]
    [Authorize(Roles = DomainContracts.MemberRole)]
    public async Task<IActionResult> ChangeEmail(string actionType, [FromBody] EmailRequest body,
        [FromServices] EmailChangeService changes, [FromServices] AuthService auth, [FromServices] LoginThrottle throttle)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var stamp = User.FindFirstValue(MemberSession.StampClaim);
        if (email is null || body.ExpectedEmail != email)
            return Conflict(new { error = "Your signed-in account changed. Reload before continuing." });
        if (actionType == "cancel")
        {
            await changes.CancelAsync(MemberId, email, stamp);
            return Ok(new { ok = true });
        }
        var address = body.NewEmail?.Trim().ToLowerInvariant() ?? "";
        if (!InputRules.IsEmail(address) || address == email)
            return BadRequest(new { error = "Choose a valid address different from your current email." });
        if (actionType == "start")
        {
            if (string.IsNullOrWhiteSpace(body.CurrentPassword) || body.CurrentPassword.Length > FieldLimits.Max("/login", "password"))
                return BadRequest(new { error = "Enter your current password." });
            var ip = VisitorAddress.Of(HttpContext);
            if (!throttle.TryBegin(email, ip)) return StatusCode(429, new { error = "Try again in five minutes." });
            var user = await auth.ValidateAsync(email, body.CurrentPassword);
            if (user is null || user.Id != MemberId || user.SessionStamp != stamp || user.LockedAt != null)
                return BadRequest(new { error = "The current password is incorrect." });
            throttle.Succeeded(email, ip);
            return await changes.StartAsync(user, address) switch
            {
                200 => Ok(new { ok = true }),
                409 => Conflict(new { error = "This email is unavailable." }),
                429 => StatusCode(429, new { error = "Wait five minutes between requests or enter your existing codes." }),
                _ => StatusCode(503, new { error = "We could not send both codes. Your email is unchanged. Try again in five minutes." })
            };
        }
        if (actionType != "confirm" || body.CurrentCode?.Length != 8 || body.NewCode?.Length != 8)
            return BadRequest(new { error = "Enter both eight-digit codes." });
        try
        {
            var updated = await changes.ConfirmAsync(MemberId, email, stamp, address, body.CurrentCode, body.NewCode);
            if (updated is null) return BadRequest(new { error = "Invalid or expired codes. Check both addresses or request new codes." });
            await MemberSession.SignInAsync(HttpContext, updated);
            return Ok(new { ok = true });
        }
        catch (MongoDB.Driver.MongoCommandException ex) when (ex.Code == 11000)
        {
            return Conflict(new { error = "This email is unavailable." });
        }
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

        var address = VisitorAddress.Of(HttpContext);
        if (!throttle.TryBegin(email, address))
            return StatusCode(429, new { error = "Too many failed attempts. Try again in five minutes." });
        var verified = await auth.ValidateAsync(email, body.CurrentPassword);
        if (verified is null || verified.Id != MemberId || verified.SessionStamp != User.FindFirstValue(MemberSession.StampClaim))
            return BadRequest(new { error = "The current password is incorrect." });
        throttle.Succeeded(email, address);
        var updated = await auth.ChangePasswordAsync(verified, body.NewPassword);
        if (updated is null) return Conflict(new { error = "Your password changed. Log in again." });
        await MemberSession.SignInAsync(HttpContext, updated);
        return Ok(new { ok = true });
    }

    /// <summary>POST /api/v1/account/queries — "raise a query": store a question for the admin.</summary>
    [HttpPost("api/v1/account/queries")]
    public async Task<IActionResult> CreateQuery([FromBody] AccountService.QueryRequest? body) =>
        Respond(await _service.CreateQuery(body, MemberId));
}
