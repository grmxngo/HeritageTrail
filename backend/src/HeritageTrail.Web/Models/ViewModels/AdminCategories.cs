using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Categories" page: every category with the number of sites that use it.</summary>
public sealed class AdminCategories
{
    public required List<Category> Categories { get; init; }

    /// <summary>Category name → number of sites in that category; a category without sites can be deleted.</summary>
    public required Dictionary<string, int> Counts { get; init; }
}

/// <summary>Data for the "rename category" form.</summary>
public sealed class AdminCategoryEdit
{
    /// <summary>The category as it is stored now.</summary>
    public required Category Category { get; init; }

    /// <summary>The name in the text box: the stored name, or what was typed before a refused save.</summary>
    public required string Name { get; init; }

    /// <summary>The name this form was opened with. A different stored name means someone else renamed it.</summary>
    public required string Original { get; init; }

    /// <summary>How many sites will show the new name.</summary>
    public required long SiteCount { get; init; }
}
