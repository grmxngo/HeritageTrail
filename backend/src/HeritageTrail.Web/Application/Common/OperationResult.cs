namespace HeritageTrail.Web.Application.Common;

/// <summary>
/// The result of one use case: its outcome plus the payload (the data on success, an error object otherwise).
/// </summary>
/// <remarks>
/// Application services return this instead of <c>IActionResult</c> so that they contain no HTTP knowledge and
/// could be reused from a background job or a test. <c>ApiControllerBase.Respond</c> is the single place that
/// turns an outcome into a status code.
/// </remarks>
public sealed record OperationResult(Outcome Outcome, object Value);

/// <summary>How a use case ended.</summary>
public enum Outcome
{
    /// <summary>The request succeeded.</summary>
    Success,

    /// <summary>The input was incomplete or invalid (HTTP 400).</summary>
    Invalid,

    /// <summary>The addressed document does not exist (HTTP 404).</summary>
    Missing,

    /// <summary>A newer revision has already been saved (HTTP 409).</summary>
    Conflict,

    /// <summary>An upstream dependency such as mail delivery failed (HTTP 503).</summary>
    Unavailable
}

/// <summary>Base class for application services with the four result constructors.</summary>
public abstract class ApplicationService
{
    /// <summary>200 with <paramref name="value"/>.</summary>
    protected static OperationResult Ok(object value) => new(Outcome.Success, value);

    /// <summary>400 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult BadRequest(object value) => new(Outcome.Invalid, value);

    /// <summary>404 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult NotFound(object value) => new(Outcome.Missing, value);

    /// <summary>503 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult Unavailable(object value) => new(Outcome.Unavailable, value);
}
