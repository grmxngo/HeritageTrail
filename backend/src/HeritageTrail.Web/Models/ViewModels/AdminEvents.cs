using HeritageTrail.Web.Models.Forms;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Our Programmes" list in the admin console.</summary>
public sealed class AdminEvents
{
    /// <summary>Every programme: the next one first, then the finished ones.</summary>
    public required List<Event> Events { get; init; }

    /// <summary>Programmes with attendance, finished or cancelled: they can no longer be edited.</summary>
    public HashSet<string> Locked { get; init; } = [];

    /// <summary>Names of the coordinators by account id.</summary>
    public Dictionary<string, string> Coordinators { get; init; } = [];

    /// <summary>Programme id → number of members who registered interest; shown as a link to the name list.</summary>
    public required Dictionary<string, int> InterestCounts { get; init; }
}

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

/// <summary>Data for the "who is interested" page of one programme.</summary>
public sealed class AdminInterested
{
    /// <summary>The programme whose list is shown.</summary>
    public required Event Ev { get; init; }

    /// <summary>Members who registered interest, in the order they did.</summary>
    public required List<User> Users { get; init; }

    /// <summary>The interest records; used to print when each member registered.</summary>
    public required List<EventInterest> Interests { get; init; }
}
