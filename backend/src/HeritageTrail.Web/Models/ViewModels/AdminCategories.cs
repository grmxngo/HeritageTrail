using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Categories" page: every category with the number of sites that use it.</summary>
public sealed class AdminCategories
{
    public required List<Category> Categories { get; init; }

    /// <summary>Category name → number of sites in that category; a category without sites can be deleted.</summary>
    public required Dictionary<string, int> Counts { get; init; }
}
