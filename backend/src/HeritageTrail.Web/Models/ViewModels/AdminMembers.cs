using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Members" page: every registered member of the website.</summary>
public sealed class AdminMembers
{
    /// <summary>Member and coordinator accounts, ordered by name; only those matching the search when one was typed.</summary>
    public required List<User> Members { get; init; }

    /// <summary>The search text typed by the admin, echoed back into the search box.</summary>
    public string? Query { get; init; }
}
