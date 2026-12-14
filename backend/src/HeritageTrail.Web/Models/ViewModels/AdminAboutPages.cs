using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "About pages" list in the admin console.</summary>
public sealed class AdminAboutPages
{
    /// <summary>The six pages named by the brief, each with an Edit link.</summary>
    public required List<AboutPage> Pages { get; init; }
}
