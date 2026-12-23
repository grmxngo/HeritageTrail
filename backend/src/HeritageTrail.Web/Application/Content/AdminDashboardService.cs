using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

/// <summary>Collects the numbers shown on the first admin page.</summary>
public sealed class AdminDashboardService(IHeritageTrailDb db)
{
    /// <summary>Counts each kind of record and loads the five newest member queries.</summary>
    public async Task<AdminDashboard> LoadAsync()
    {
        return new AdminDashboard
        {
            // Image files waiting to be removed from storage. A number that stays high means storage is unreachable.
            PendingDeletions = await db.AssetDeletions.CountDocumentsAsync(job => !job.Staged),
            Sites = await db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty),
            Events = await db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty),
            Members = await db.Users.CountDocumentsAsync(user => user.Role == DomainContracts.MemberRole || user.Role == DomainContracts.CoordinatorRole),
            OpenQueries = await db.Queries.CountDocumentsAsync(query => query.Status == DomainContracts.QueryOpen),
            ContactMessages = await db.ContactMessages.CountDocumentsAsync(FilterDefinition<ContactMessage>.Empty),
            RecentQueries = await db.Queries
                .Find(FilterDefinition<MemberQuery>.Empty)
                .SortByDescending(query => query.CreatedAt)
                .Limit(5)
                .ToListAsync(),
        };
    }
}
