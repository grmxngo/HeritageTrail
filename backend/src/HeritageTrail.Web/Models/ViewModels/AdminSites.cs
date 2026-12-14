using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Sites" list and the "Other heritage locations" list in the admin console.</summary>
public sealed class AdminSites
{
    /// <summary>The entries shown in the table, ordered by name.</summary>
    public required List<HeritageSite> Sites { get; init; }

    /// <summary>Site id → number of programmes that take place there (upcoming and past).</summary>
    public required Dictionary<string, int> ProgrammeCounts { get; init; }
}
