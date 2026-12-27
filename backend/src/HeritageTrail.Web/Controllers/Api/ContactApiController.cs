using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Contact API for the public "Contact Us" page: the office details and the message form.
/// </summary>
[ApiController]
public sealed class ContactApiController : ApiControllerBase
{
    private readonly ContactService _service;

    public ContactApiController(ContactService service) => _service = service;

    /// <summary>GET /api/v1/contact — the organisation's address, phone, e-mail and note.</summary>
    [HttpGet("api/v1/contact")]
    public async Task<IActionResult> Info([FromServices] IEmailSender mail) => Respond(await _service.Info(mail.Configured));

    /// <summary>POST /api/v1/contact — stores a message sent through the form.</summary>
    [HttpPost("api/v1/contact")]
    public async Task<IActionResult> Send([FromBody] ContactService.ContactRequest? body) => Respond(await _service.Send(body));
}
