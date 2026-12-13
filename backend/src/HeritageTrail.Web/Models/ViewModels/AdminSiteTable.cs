using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Shared table model for Admin Sites and Admin Other Heritage Locations.</summary>
public sealed class AdminSiteTable
{
    public required List<HeritageSite> Sites { get; init; }
    public required Dictionary<string, int> ProgrammeCounts { get; init; }
    public required string EmptyMessage { get; init; }
    public required string DeleteBlockedReason { get; init; }
}
