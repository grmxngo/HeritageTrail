using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Our Programmes" list in the admin console.</summary>
public sealed class AdminEvents
{
    /// <summary>Every programme, newest start first.</summary>
    public required List<Event> Events { get; init; }

    /// <summary>Programme id → number of members who registered interest; shown as a link to the name list.</summary>
    public required Dictionary<string, int> InterestCounts { get; init; }
}
