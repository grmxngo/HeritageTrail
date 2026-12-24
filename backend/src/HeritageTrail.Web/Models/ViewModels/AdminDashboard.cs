using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Numbers and lists shown on the admin dashboard (the first page after signing in).</summary>
public sealed class AdminDashboard
{
    /// <summary>Retired images awaiting confirmation from object storage.</summary>
    public long PendingDeletions { get; init; }

    /// <summary>Queries still waiting for a reply.</summary>
    public long OpenQueries { get; init; }

    /// <summary>Messages from the public Contact Us form that nobody has handled yet.</summary>
    public long ContactMessages { get; init; }

    /// <summary>Up to five queries without a reply, the longest waiting first.</summary>
    public required List<MemberQuery> WaitingQueries { get; init; }

    /// <summary>Up to five programmes that have not finished, the next one first.</summary>
    public required List<Event> NextProgrammes { get; init; }

    /// <summary>Programmes that are over but not finished, with people whose attendance is still open.</summary>
    public required List<Event> Unfinished { get; init; }
}
