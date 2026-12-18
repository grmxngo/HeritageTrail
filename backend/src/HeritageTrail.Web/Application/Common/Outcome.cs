namespace HeritageTrail.Web.Application.Common;

/// <summary>How a use case ended.</summary>
public enum Outcome
{
    /// <summary>The request succeeded.</summary>
    Success,

    /// <summary>The input was incomplete or invalid (HTTP 400).</summary>
    Invalid,

    /// <summary>The addressed document does not exist (HTTP 404).</summary>
    Missing,

    /// <summary>An upstream dependency such as mail delivery failed (HTTP 503).</summary>
    Unavailable
}
