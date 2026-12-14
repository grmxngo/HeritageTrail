using HeritageTrail.Web.Application.Sites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Heritage-site API for the public website: search and filter, one site, its programmes, and inviting a friend.
/// Reading is open to everyone; inviting requires a signed-in member.
/// </summary>
[ApiController]
[Route("api/v1/sites")]
public sealed class SitesApiController : ApiControllerBase
{
    private readonly SitesService _service;

    public SitesApiController(SitesService service) => _service = service;

    /// <summary>POST /api/v1/sites/{slug}/invite — sends an invitation mail for one site (members only).</summary>
    [HttpPost("{slug}/invite")]
    [Authorize]
    public async Task<IActionResult> Invite(string slug, [FromBody] SitesService.InviteRequest? body) =>
        Respond(await _service.Invite(slug, body, MemberId, User.Identity?.Name));

    /// <summary>
    /// GET /api/v1/sites — the list, page by page, with optional ?category=, ?q=, ?page=, ?pageSize= and ?associated=.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? category,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool? associated = null) =>
        Respond(await _service.List(category, q, page, pageSize, associated));

    /// <summary>GET /api/v1/sites/{slug} — one site for the detail page.</summary>
    [HttpGet("{slug}")]
    public async Task<IActionResult> Get(string slug) => Respond(await _service.Get(slug));

    /// <summary>GET /api/v1/sites/{slug}/events — the programmes at one site.</summary>
    [HttpGet("{slug}/events")]
    public async Task<IActionResult> Events(string slug) => Respond(await _service.Events(slug));
}
