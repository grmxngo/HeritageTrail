using HeritageTrail.Web.Models.Forms;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Sites" list and the "Other heritage locations" list in the admin console.</summary>
public sealed class AdminSites
{
    /// <summary>The entries shown in the table, ordered by name.</summary>
    public required List<HeritageSite> Sites { get; init; }

    /// <summary>Site id → number of programmes that take place there (upcoming and past).</summary>
    public required Dictionary<string, int> ProgrammeCounts { get; init; }
}

/// <summary>Data for the "new / edit site" form (also used for associated heritage locations).</summary>
public sealed class AdminSiteEdit
{
    /// <summary>The form values: empty defaults for a new entry, the stored values for an existing one.</summary>
    public required SiteInput Input { get; init; }

    /// <summary>Choices for the "Category" select.</summary>
    public required List<Category> Categories { get; init; }

    /// <summary>Images currently attached, in order; shown as thumbnails with a remove button each.</summary>
    public required List<string> Images { get; init; }

    /// <summary>True when the form creates an entry (the heading and button wording depend on it).</summary>
    public bool IsNew { get; init; }

    /// <summary>Why the site cannot be added to the homepage now; null when it can, or is already there.</summary>
    public string? HomepageFull { get; init; }
}

/// <summary>Shared table model for Admin Sites and Admin Other Heritage Locations.</summary>
public sealed class AdminSiteTable
{
    public required List<HeritageSite> Sites { get; init; }
    public required Dictionary<string, int> ProgrammeCounts { get; init; }
    public required string EmptyMessage { get; init; }
    public required string DeleteBlockedReason { get; init; }
}
