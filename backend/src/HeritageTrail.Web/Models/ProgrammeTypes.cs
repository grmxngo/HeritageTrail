namespace HeritageTrail.Web.Models;

/// <summary>
/// The four kinds of programme the brief asks for in "Our Programmes":
/// heritage awareness, cultural activities, exhibitions and heritage walks.
/// Each kind has a short code that is stored in the database and a readable name that is shown to people.
/// </summary>
public static class ProgrammeTypes
{
    /// <summary>Code → readable name. The code is what the admin form posts and what the API filters by.</summary>
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["awareness"] = "Heritage awareness",
        ["cultural"] = "Cultural activity",
        ["exhibition"] = "Exhibition",
        ["walk"] = "Heritage walk",
    };

    /// <summary>True when <paramref name="code"/> is one of the four kinds.</summary>
    public static bool IsValid(string? code) => code is not null && All.ContainsKey(code);
}
