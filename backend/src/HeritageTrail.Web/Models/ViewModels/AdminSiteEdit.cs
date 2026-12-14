using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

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
}
