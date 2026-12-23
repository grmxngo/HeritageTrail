using HeritageTrail.Web.Models;

namespace HeritageTrail.Web.Models.ViewModels;

/// <summary>Numbers and lists shown on the admin dashboard (the first page after signing in).</summary>
public sealed class AdminDashboard
{
    /// <summary>Retired images awaiting confirmation from object storage.</summary>
    public long PendingDeletions { get; init; }

    /// <summary>Total heritage sites, including associated locations.</summary>
    public long Sites { get; init; }

    /// <summary>Total programmes, upcoming and past.</summary>
    public long Events { get; init; }

    /// <summary>Member and coordinator accounts.</summary>
    public long Members { get; init; }

    /// <summary>Queries still waiting for a reply.</summary>
    public long OpenQueries { get; init; }

    /// <summary>Messages received through the public Contact Us form.</summary>
    public long ContactMessages { get; init; }

    /// <summary>The five most recent queries, so the admin sees new questions without leaving the dashboard.</summary>
    public required List<MemberQuery> RecentQueries { get; init; }
}
