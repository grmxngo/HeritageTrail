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
public sealed class SitesApiController(SitesService sites, InvitationService invitations) : ApiControllerBase
{
    /// <summary>POST /api/v1/sites/{slug}/invite — sends an invitation mail for one site (members only).</summary>
    [HttpPost("{slug}/invite")]
    [Authorize]
    public async Task<IActionResult> Invite(string slug, [FromBody] InvitationService.InviteRequest? body) =>
        Respond(await invitations.Invite(slug, body, MemberId, User.Identity?.Name));

    /// <summary>
    /// GET /api/v1/sites — the list, page by page, with optional ?category=, ?q=, ?page=, ?pageSize= and ?associated=.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? category,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool? associated = null,
        [FromQuery] bool directory = false) =>
        Respond(await sites.List(category, q, page, pageSize, associated, directory));

    /// <summary>GET /api/v1/sites/{slug} — one site for the detail page.</summary>
    [HttpGet("{slug}")]
    public async Task<IActionResult> Get(string slug, [FromQuery] bool guide = false) =>
        Respond(await sites.Get(slug, guide));

    /// <summary>GET /api/v1/sites/{slug}/events — the programmes at one site.</summary>
    [HttpGet("{slug}/events")]
    public async Task<IActionResult> Events(string slug) => Respond(await sites.Events(slug));
}
