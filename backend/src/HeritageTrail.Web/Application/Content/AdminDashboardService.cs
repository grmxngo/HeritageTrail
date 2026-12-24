using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

/// <summary>Collects what is shown on the first admin page.</summary>
public sealed class AdminDashboardService(IHeritageTrailDb db)
{
    /// <summary>How many queries and contact messages are waiting. The side menu shows it on every admin page.</summary>
    public async Task<(long OpenQueries, long ContactMessages)> WaitingAsync() =>
        (await db.Queries.CountDocumentsAsync(query => query.Status == DomainContracts.QueryOpen),
         await db.ContactMessages.CountDocumentsAsync(m => m.HandledAt == null));

    /// <summary>Loads what needs attention: open queries and the next programmes.</summary>
    public async Task<AdminDashboard> LoadAsync()
    {
        var now = DateTime.UtcNow;
        var ended = await db.Events.Find(ev => ev.EndDate < now && ev.FinishedAt == null && ev.CancelledAt == null)
            .SortBy(ev => ev.EndDate).ToListAsync();
        var ids = ended.Select(ev => ev.Id).ToList();
        var attended = (await db.Interests.Find(i => ids.Contains(i.EventId)).Project(i => i.EventId).ToListAsync()).ToHashSet();
        return new AdminDashboard
        {
            // Image files waiting to be removed from storage. A number that stays high means storage is unreachable.
            PendingDeletions = await db.AssetDeletions.CountDocumentsAsync(job => !job.Staged),
            OpenQueries = await db.Queries.CountDocumentsAsync(query => query.Status == DomainContracts.QueryOpen),
            ContactMessages = await db.ContactMessages.CountDocumentsAsync(m => m.HandledAt == null),
            WaitingQueries = await db.Queries
                .Find(query => query.Status == DomainContracts.QueryOpen)
                .SortBy(query => query.CreatedAt)
                .Limit(5)
                .ToListAsync(),
            Unfinished = [.. ended.Where(ev => attended.Contains(ev.Id))],
            NextProgrammes = await db.Events
                .Find(ev => ev.EndDate >= now && ev.FinishedAt == null && ev.CancelledAt == null)
                .SortBy(ev => ev.StartDate)
                .Limit(5)
                .ToListAsync(),
        };
    }
}
