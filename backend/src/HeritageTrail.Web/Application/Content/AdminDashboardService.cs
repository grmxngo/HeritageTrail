using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

public sealed class AdminDashboardService(IHeritageTrailDb db)
{
    public async Task<AdminDashboard> LoadAsync()
    {
        return new AdminDashboard
        {
            PendingDeletions = await db.AssetDeletions.CountDocumentsAsync(job => !job.Staged),
            Sites = await db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty),
            Events = await db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty),
            Members = await db.Users.CountDocumentsAsync(user => user.Role == DomainContracts.MemberRole),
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
