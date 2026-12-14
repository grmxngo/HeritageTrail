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
    [HttpGet("{slug}/interest")]
    public async Task<IActionResult> GetInterest(string slug) => Respond(await _service.GetInterest(slug, MemberId));

    /// <summary>POST /api/v1/events/{slug}/interest — register (first call) or withdraw (second call) interest.</summary>
    [HttpPost("{slug}/interest")]
    [Authorize]
    public async Task<IActionResult> ToggleInterest(string slug) => Respond(await _service.ToggleInterest(slug, MemberId));
}
