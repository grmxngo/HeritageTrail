using HeritageTrail.Web.Application.Accounts;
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
    [HttpGet("api/v1/account")]
    public async Task<IActionResult> Index() => Respond(await _service.Index(MemberId));

    /// <summary>POST /api/v1/account/queries — "raise a query": store a question for the admin.</summary>
    [HttpPost("api/v1/account/queries")]
    public async Task<IActionResult> CreateQuery([FromBody] AccountService.QueryRequest? body) =>
        Respond(await _service.CreateQuery(body, MemberId));
}
