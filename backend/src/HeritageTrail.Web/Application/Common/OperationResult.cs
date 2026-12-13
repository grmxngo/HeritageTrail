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
