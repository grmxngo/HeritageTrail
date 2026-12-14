using System.Security.Claims;
using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Api;

/// <summary>
/// Shared behaviour of the JSON API controllers.
/// </summary>
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    /// Id of the signed-in member, read from the claim that was put into the cookie at sign-in.
    /// Only meaningful on actions marked [Authorize]; otherwise the value is null.
    /// </summary>
    protected string MemberId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>
    /// Turns the outcome of an application service into an HTTP answer. This is the one place where the
    /// application's outcome vocabulary meets HTTP status codes:
    /// Success → 200, Invalid → 400, Missing → 404, Conflict → 409. The payload is the same object in both cases
    /// (data on success, <c>{{ error: "…" }}</c> otherwise).
    /// </summary>
    protected IActionResult Respond(OperationResult result) => result.Outcome switch
    {
        Outcome.Success => Ok(result.Value),
        Outcome.Invalid => BadRequest(result.Value),
        Outcome.Missing => NotFound(result.Value),
        Outcome.Conflict => Conflict(result.Value),
        Outcome.Unavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, result.Value),
        _ => throw new InvalidOperationException("Unknown application outcome.")
    };
}
