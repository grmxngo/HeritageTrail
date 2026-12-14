using HeritageTrail.Web.Application.Common;

namespace HeritageTrail.Web.Models;

/// <summary>
/// The four kinds of programme the brief asks for in "Our Programmes":
/// heritage awareness, cultural activities, exhibitions and heritage walks.
/// Definitions are loaded from <c>shared/contracts/domain.json</c>.
/// </summary>
public static class ProgrammeTypes
{
    /// <summary>Code → readable name. The code is what the admin form posts and what the API filters by.</summary>
    public static IReadOnlyDictionary<string, string> All => DomainContracts.ProgrammeTypes;

    /// <summary>True when <paramref name="code"/> is one of the four kinds.</summary>
    public static bool IsValid(string? code) => code is not null && All.ContainsKey(code);
}
