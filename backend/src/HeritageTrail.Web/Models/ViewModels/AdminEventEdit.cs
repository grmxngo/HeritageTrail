using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "new / edit programme" form.</summary>
public sealed class AdminEventEdit
{
    /// <summary>The form values: empty defaults for a new programme, the stored values for an existing one.</summary>
    public required EventInput Input { get; init; }

    /// <summary>Sites the programme can be attached to in the "Site" select.</summary>
    public required List<HeritageSite> Sites { get; init; }

    /// <summary>Poster already stored for the programme; shown as a preview next to the upload control.</summary>
    public string? CurrentPoster { get; init; }

    /// <summary>True when the form creates a programme (the heading and button wording depend on it).</summary>
    public bool IsNew { get; init; }
}
