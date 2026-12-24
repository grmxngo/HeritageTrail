using HeritageTrail.Web.Application.Content;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Content API for the public website: the "About us" pages, the categories and the gallery.
/// Everything here is read-only and public; the admin console is where this content is changed.
/// </summary>
[ApiController]
public sealed class ContentApiController : ApiControllerBase
{
    private readonly ContentService _service;

    public ContentApiController(ContentService service) => _service = service;

    /// <summary>GET /api/v1/about — the six "About us" pages.</summary>
    [HttpGet("api/v1/about")]
    public async Task<IActionResult> AboutPages() => Respond(await _service.AboutPages());

    /// <summary>GET /api/v1/about/{slug} — one "About us" page.</summary>
    [HttpGet("api/v1/about/{slug}")]
    public async Task<IActionResult> AboutPage(string slug) => Respond(await _service.AboutPage(slug));

    /// <summary>GET /api/v1/categories — the site categories for the filter chips.</summary>
    [HttpGet("api/v1/categories")]
    public async Task<IActionResult> Categories() => Respond(await _service.Categories());

    /// <summary>GET /api/v1/gallery — the images of the public gallery.</summary>
    [HttpGet("api/v1/gallery")]
    public async Task<IActionResult> Gallery() => Respond(await _service.Gallery());

    /// <summary>The gallery photographs linked to one site or programme.</summary>
    [HttpGet("api/v1/gallery/related")]
    public async Task<IActionResult> RelatedPhotographs([FromQuery] string refType, [FromQuery] string refId) =>
        Respond(await _service.RelatedPhotographs(refType, refId));
}
