using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Data for the "Queries" page where the admin replies to members' questions.</summary>
public sealed class AdminQueries
{
    /// <summary>Every query, open questions first, with its status ("Open" or "Answered") and reply.</summary>
    public required List<MemberQuery> Queries { get; init; }

    /// <summary>The members who raised these queries, used to print the name above each question.</summary>
    public required IReadOnlyDictionary<string, User> Users { get; init; }
}
