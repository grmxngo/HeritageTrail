namespace HeritageTrail.Web.Application.Common;

/// <summary>Base class for application services with the four result constructors.</summary>
public abstract class ApplicationService
{
    /// <summary>200 with <paramref name="value"/>.</summary>
    protected static OperationResult Ok(object value) => new(Outcome.Success, value);

    /// <summary>400 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult BadRequest(object value) => new(Outcome.Invalid, value);

    /// <summary>404 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult NotFound(object value) => new(Outcome.Missing, value);

    /// <summary>409 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult Conflict(object value) => new(Outcome.Conflict, value);

    /// <summary>503 with the error in <paramref name="value"/>.</summary>
    protected static OperationResult Unavailable(object value) => new(Outcome.Unavailable, value);
}
