using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

public sealed class AdminMembersService(IHeritageTrailDb db)
{
    public async Task<AdminMembers> ListAsync(string? q)
    {
        var filter = Builders<User>.Filter.Eq(user => user.Role, DomainContracts.MemberRole);

        var search = (q ?? "").Trim();
        if (search.Length > 0)
        {
            if (search.Length > InputRules.SearchLength) search = search[..InputRules.SearchLength];
            var pattern = new BsonRegularExpression(InputRules.LiteralSearch(search), "i");
            filter &= Builders<User>.Filter.Or(
                Builders<User>.Filter.Regex(user => user.Name, pattern),
                Builders<User>.Filter.Regex(user => user.Email, pattern));
        }

        var members = await db.Users.Find(filter).SortBy(user => user.Name).ToListAsync();
        return new AdminMembers { Members = members, Query = search.Length > 0 ? search : null };
    }
}
