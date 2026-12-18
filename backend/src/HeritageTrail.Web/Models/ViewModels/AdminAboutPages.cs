namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "About pages" list in the admin console.</summary>
public sealed class AdminAboutPages
{
    /// <summary>The six pages named by the brief, each with an Edit link.</summary>
    public required List<AboutPage> Pages { get; init; }
}

/// <summary>Data for the "edit one About us page" form.</summary>
public sealed class AdminAboutEdit
{
    /// <summary>The page being edited: its slug is fixed, its title and content can be changed.</summary>
    public required AboutPage Page { get; init; }
}
