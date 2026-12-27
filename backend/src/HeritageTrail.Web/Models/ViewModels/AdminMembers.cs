using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Members" page: the registered members that match the search and the filter.</summary>
public sealed class AdminMembers
{
    public string? Role { get; init; }
    public int Total { get; init; }
    public int Page { get; init; }
    public int Pages { get; init; }

    /// <summary>Member and coordinator accounts, ordered by name.</summary>
    public required List<User> Members { get; init; }

    /// <summary>The search text typed by the admin, echoed back into the search box.</summary>
    public string? Query { get; init; }

    /// <summary>"open", "locked", or null for all members.</summary>
    public string? Status { get; init; }
}

/// <summary>Data for the page of one member: the profile and everything the member has done.</summary>
public sealed class AdminMember
{
    public required User User { get; init; }

    /// <summary>Programmes the member wants to join, the latest first.</summary>
    public required List<Event> Programmes { get; init; }

    /// <summary>Unfinished programmes a coordinator is in charge of.</summary>
    public required List<Event> Coordinates { get; init; }

    public required List<MemberQuery> Queries { get; init; }
    public required List<Invitation> Invitations { get; init; }
    public List<Story> Stories { get; init; } = [];

    /// <summary>Names of the invited places by site id.</summary>
    public required Dictionary<string, string> SiteNames { get; init; }
}
