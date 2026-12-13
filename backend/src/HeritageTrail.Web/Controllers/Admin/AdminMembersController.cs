using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "Can view all the registered Member of the website". A read-only list of everyone who registered,
/// with the personal and professional data they gave.
/// </summary>
public sealed class AdminMembersController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;

    public AdminMembersController(IHeritageTrailDb db) : base("Members")
    {
        _db = db;
    }

    /// <summary>GET /admin/members?q=… — every member by name, or only those matching a search text.</summary>
    [HttpGet("/admin/members")]
    public async Task<IActionResult> Members(string? q)
    {
        // Every account with the "user" role is a member (the admin account itself is not listed).
        var filter = Builders<User>.Filter.Eq(user => user.Role, "user");

        // With a search text, keep the members whose name or e-mail address contains it, in any case.
        // The text is escaped first so regex characters are matched literally.
        var search = (q ?? "").Trim();
        if (search.Length > 0)
        {
            if (search.Length > InputRules.SearchLength) search = search[..InputRules.SearchLength];
            var pattern = new BsonRegularExpression(InputRules.LiteralSearch(search), "i");
            filter &= Builders<User>.Filter.Or(
                Builders<User>.Filter.Regex(user => user.Name, pattern),
                Builders<User>.Filter.Regex(user => user.Email, pattern));
        }

        var members = await _db.Users.Find(filter).SortBy(user => user.Name).ToListAsync();
        return View(new AdminMembers { Members = members, Query = search.Length > 0 ? search : null });
    }
}
