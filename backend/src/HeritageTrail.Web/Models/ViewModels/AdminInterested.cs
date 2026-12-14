using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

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
