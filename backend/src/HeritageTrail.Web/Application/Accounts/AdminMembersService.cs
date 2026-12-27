using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

/// <summary>Lists registered members for staff, shows one member, and locks or unlocks an account.</summary>
public sealed class AdminMembersService(IHeritageTrailDb db)
{
    public const int MaxReasonLength = 300;
    public Task<EditResult> ChangeRoleAsync(string id, string role) => db.CatalogueWriteAsync(async session =>
    {
        if (role is not (DomainContracts.MemberRole or DomainContracts.CoordinatorRole)) return EditResult.Missing;
        var previous = role == DomainContracts.CoordinatorRole ? DomainContracts.MemberRole : DomainContracts.CoordinatorRole;
        var result = await db.Users.UpdateOneAsync(session, u => u.Id == id && u.Role == previous && (role == DomainContracts.MemberRole || u.LockedAt == null),
            Builders<User>.Update.Set(u => u.Role, role).Set(u => u.RoleChangedAt, DateTime.UtcNow)
                .Set(u => u.SessionStamp, Guid.NewGuid().ToString("N")).Unset(u => u.EmailChangeHash).Unset(u => u.VerificationHash));
        if (result.ModifiedCount != 1) return EditResult.Conflict;
        if (role == DomainContracts.MemberRole)
        {
            var released = await ReleaseAsync(session, id);
            return EditResult.Notice(released == 0 ? "Coordinator role removed." : $"Coordinator role removed. Programmes to reassign: {released}.");
        }
        return EditResult.Notice("This member is now a coordinator. They see their programmes after logging in again.");
    });

    // Takes the programmes that are still to be run away from a coordinator. Returns how many there were.
    private async Task<long> ReleaseAsync(IClientSessionHandle session, string id) =>
        (await db.Events.UpdateManyAsync(session, e => e.CoordinatorId == id && e.FinishedAt == null && e.CancelledAt == null,
            Builders<Event>.Update.Unset(e => e.CoordinatorId).Unset(e => e.CoordinatorSeenAt).Set(e => e.PreviousCoordinatorId, id).Inc(e => e.Revision, 1))).ModifiedCount;

    /// <summary>Finds members whose name or email contains the search text. Administrators are never listed.</summary>
    public async Task<AdminMembers> ListAsync(string? q, string? status = null, string? role = null, int page = 1)
    {
        var filter = Builders<User>.Filter.In(user => user.Role,
            new[] { DomainContracts.MemberRole, DomainContracts.CoordinatorRole });

        if (status == "locked") filter &= Builders<User>.Filter.Ne(user => user.LockedAt, null);
        else if (status == "open") filter &= Builders<User>.Filter.Eq(user => user.LockedAt, null);
        else status = null;

        if (role is DomainContracts.MemberRole or DomainContracts.CoordinatorRole)
            filter &= Builders<User>.Filter.Eq(user => user.Role, role);
        else role = null;
        var search = (q ?? "").Trim();
        if (search.Length > InputRules.SearchLength) search = search[..InputRules.SearchLength];
        var words = SiteSearch.Fold(search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var query = db.Users.Find(filter).SortBy(user => user.Name).ThenBy(user => user.Id)
            .Project(u => new User { Id = u.Id, Name = u.Name, Email = u.Email, Role = u.Role,
                LockedAt = u.LockedAt, EmailVerifiedAt = u.EmailVerifiedAt });

        const int size = 25;
        List<User>? matches = null;
        if (words.Length > 0)
        {
            // Keep accent-insensitive word matching before paging ("tran quan" finds Trần Minh Quân).
            matches = await query.ToListAsync();
            matches.RemoveAll(user => !words.All((SiteSearch.Fold(user.Name) + '\n' + user.Email).Contains));
        }

        var total = matches?.Count ?? checked((int)await db.Users.CountDocumentsAsync(filter));
        var pages = Math.Max(1, (total - 1) / size + 1);
        page = Math.Clamp(page, 1, pages);
        var offset = (page - 1) * size;
        var members = matches is null
            ? await query.Skip(offset).Limit(size).ToListAsync()
            : matches.Skip(offset).Take(size).ToList();
        return new AdminMembers { Members = members, Total = total, Page = page, Pages = pages,
            Query = search.Length > 0 ? search : null, Status = status, Role = role };
    }

    /// <summary>One member with everything they have done, or null when there is no such member.</summary>
    public async Task<AdminMember?> FindAsync(string id)
    {
        var user = await db.Users.Find(u => u.Id == id && u.Role != DomainContracts.AdminRole).FirstOrDefaultAsync();
        if (user is null) return null;

        var eventIds = await db.Interests.Find(i => i.UserId == id).Project(i => i.EventId).ToListAsync();
        var invitations = await db.Invitations.Find(i => i.FromUserId == id).SortByDescending(i => i.SentAt).ToListAsync();
        var siteIds = invitations.Select(i => i.SiteId).Distinct().ToList();
        var sites = await db.Sites.Find(s => siteIds.Contains(s.Id)).Project(s => new { s.Id, s.Name }).ToListAsync();
        return new AdminMember
        {
            User = user,
            Programmes = await db.Events.Find(e => eventIds.Contains(e.Id)).SortByDescending(e => e.StartDate).ToListAsync(),
            Coordinates = await db.Events.Find(e => e.CoordinatorId == id && e.FinishedAt == null && e.CancelledAt == null).SortBy(e => e.StartDate).ToListAsync(),
            Queries = await db.Queries.Find(q => q.UserId == id).SortByDescending(q => q.CreatedAt).ToListAsync(),
            Invitations = invitations,
            Stories = await db.Stories.Find(s => s.OwnerId == id).SortByDescending(s => s.Submitted).ThenByDescending(s => s.PublishedAt).ToListAsync(),
            SiteNames = sites.ToDictionary(s => s.Id, s => s.Name)
        };
    }

    /// <summary>
    /// Locks an account. The member is logged out at the next request and reads the reason when logging in.
    /// Nothing the member did is removed. Programmes that a coordinator still has to run are free for somebody else.
    /// </summary>
    public async Task<EditResult> LockAsync(string id, string? reason)
    {
        var text = (reason ?? "").Trim();
        if (text.Length == 0) return EditResult.Error("Write a reason. The member will read it.");
        if (text.Length > MaxReasonLength) return EditResult.Error($"The reason must be {MaxReasonLength} characters or fewer.");
        return await db.CatalogueWriteAsync(async session =>
        {
            // An open "forgot password" link stops working too.
            var result = await db.Users.UpdateOneAsync(session,
                u => u.Id == id && u.Role != DomainContracts.AdminRole && u.LockedAt == null,
                Builders<User>.Update.Set(u => u.LockedAt, DateTime.UtcNow).Set(u => u.LockReason, text)
                    .Set(u => u.SessionStamp, Guid.NewGuid().ToString("N"))
                    .Unset(u => u.VerificationHash).Unset(u => u.EmailChangeHash).Unset(u => u.ResetRequestedAt).Unset(u => u.ResetTokenHash).Unset(u => u.ResetSentAt));
            if (result.MatchedCount == 0) return EditResult.Error("This account is already locked.");
            var freed = await ReleaseAsync(session, id);
            return EditResult.Notice(freed == 0 ? "Account locked." : "Account locked. Their programmes need another coordinator.");
        });
    }

    /// <summary>Opens a locked account again.</summary>
    public async Task<EditResult> UnlockAsync(string id)
    {
        var result = await db.Users.UpdateOneAsync(
            u => u.Id == id && u.Role != DomainContracts.AdminRole && u.LockedAt != null,
            Builders<User>.Update.Unset(u => u.LockedAt).Unset(u => u.LockReason));
        return result.MatchedCount == 1 ? EditResult.Notice("Account unlocked.") : EditResult.Error("This account is not locked.");
    }
}
