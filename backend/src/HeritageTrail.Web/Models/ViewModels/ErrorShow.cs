namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>What the public error page shows for one HTTP status code.</summary>
public sealed class ErrorShow
{
    /// <summary>The status code that was re-executed, for example 404 or 500.</summary>
    public required int Code { get; init; }

    /// <summary>A short sentence in plain language; the real exception is only written to the log.</summary>
    public required string Message { get; init; }
}
