using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "edit one About us page" form.</summary>
public sealed class AdminAboutEdit
{
    /// <summary>The page being edited: its slug is fixed, its title and content can be changed.</summary>
    public required AboutPage Page { get; init; }
}
