using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

/// <summary>Lists registered members for staff.</summary>
public sealed class AdminMembersService(IHeritageTrailDb db)
{
    public Task<EditResult> ChangeRoleAsync(string id, string role) => db.CatalogueWriteAsync(async session =>
    {
        if (role is not (DomainContracts.MemberRole or DomainContracts.CoordinatorRole)) return EditResult.Missing;
        var previous = role == DomainContracts.CoordinatorRole ? DomainContracts.MemberRole : DomainContracts.CoordinatorRole;
        var result = await db.Users.UpdateOneAsync(session, u => u.Id == id && u.Role == previous,
            Builders<User>.Update.Set(u => u.Role, role));
        if (result.ModifiedCount != 1) return EditResult.Conflict;
        if (role == DomainContracts.MemberRole)
        {
            await db.Events.UpdateManyAsync(session, e => e.CoordinatorId == id && e.FinishedAt == null,
                Builders<Event>.Update.Unset(e => e.CoordinatorId).Inc(e => e.Revision, 1));
            return EditResult.Notice("Staff access removed. Reassign any unfinished programmes.");
        }
        return EditResult.Notice("Coordinator access granted. Sign in again at /auth/login to use it.");
    });

    /// <summary>Finds members whose name or email contains the search text. Administrators are never listed.</summary>
    public async Task<AdminMembers> ListAsync(string? q)
    {
        var filter = Builders<User>.Filter.In(user => user.Role,
            new[] { DomainContracts.MemberRole, DomainContracts.CoordinatorRole });

        var search = (q ?? "").Trim();
        if (search.Length > 0)
        {
            if (search.Length > InputRules.SearchLength) search = search[..InputRules.SearchLength];
            // The text is escaped, so characters such as "." or "*" are matched literally.
            var pattern = new BsonRegularExpression(InputRules.LiteralSearch(search), "i");
            filter &= Builders<User>.Filter.Or(
                Builders<User>.Filter.Regex(user => user.Name, pattern),
                Builders<User>.Filter.Regex(user => user.Email, pattern));
        }

        var members = await db.Users.Find(filter).SortBy(user => user.Name).ToListAsync();
        return new AdminMembers { Members = members, Query = search.Length > 0 ? search : null };
    }
}
