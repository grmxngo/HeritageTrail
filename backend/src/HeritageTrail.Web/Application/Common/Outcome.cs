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

    /// <summary>The request conflicts with existing data, for example an e-mail already registered (HTTP 409).</summary>
    Conflict,

    /// <summary>An upstream dependency such as mail delivery failed (HTTP 503).</summary>
    Unavailable
}
