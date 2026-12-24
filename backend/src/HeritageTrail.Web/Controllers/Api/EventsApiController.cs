using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Programme API for the public website: list, detail, and register / withdraw interest.
/// Reading is open to everyone; changing interest requires a signed-in member.
/// </summary>
[ApiController]
[Route("api/v1/events")]
public sealed class EventsApiController : ApiControllerBase
{
    private readonly EventsService _service;

    public EventsApiController(EventsService service) => _service = service;

    /// <summary>GET /api/v1/events — upcoming programmes, or all with ?all=true, narrowed with ?type=.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] bool all = false, [FromQuery] string? type = null) =>
        Respond(await _service.List(all, type));

    /// <summary>GET /api/v1/events/{slug} — one programme for the detail page.</summary>
    [HttpGet("{slug}")]
    public async Task<IActionResult> Get(string slug) => Respond(await _service.Get(slug));

    /// <summary>GET /api/v1/events/{slug}/interest — whether the current member already registered interest.</summary>
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [HttpGet("{slug}/interest")]
    public async Task<IActionResult> GetInterest(string slug) => Respond(await _service.GetInterest(slug, MemberId, User.IsInRole(DomainContracts.AdminRole)));

    // Missing intent (including an old tab posting {}) must never be read as withdrawal.
    public sealed record InterestRequest(bool? Interested, DateTimeOffset? StartDate, DateTimeOffset? RegistrationClosesAt, long? AttendanceVersion);

    /// <summary>Apply the member's explicit choice. Repeating a choice is safe.</summary>
    [HttpPost("{slug}/interest")]
    [Authorize]
    public async Task<IActionResult> SetInterest(string slug, [FromBody] InterestRequest? body)
    {
        if (body?.Interested is not bool interested)
            return BadRequest(new { error = "Refresh the programme and choose whether to register interest." });

        if (interested && User.IsInRole(DomainContracts.AdminRole))
            return BadRequest(new { error = "Use a member account to register. Administrators manage the programme instead." });

        if (body.StartDate is not DateTimeOffset start || body.RegistrationClosesAt is not DateTimeOffset close)
            return BadRequest(new { error = "Refresh the programme to confirm its start and registration deadline." });

        if (body.AttendanceVersion is not long version)
            return BadRequest(new { error = "Reload the programme to review its current venue and schedule." });
        return Respond(await _service.SetInterest(slug, MemberId, interested, start.UtcDateTime, close.UtcDateTime, version));
    }
}
