using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminDashboardController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;

    public AdminDashboardController(IHeritageTrailDb db) : base("Dashboard") => _db = db;

    /// <summary>The dashboard: counts of everything the admin manages and the latest queries.</summary>
    [HttpGet("/admin")]
    public async Task<IActionResult> Index()
    {
        return View(new AdminDashboard
        {
            Sites = await _db.Sites.CountDocumentsAsync(FilterDefinition<HeritageSite>.Empty),
            Events = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty),
            Members = await _db.Users.CountDocumentsAsync(user => user.Role == DomainContracts.MemberRole),
            OpenQueries = await _db.Queries.CountDocumentsAsync(query => query.Status == DomainContracts.QueryOpen),
            ContactMessages = await _db.ContactMessages.CountDocumentsAsync(FilterDefinition<ContactMessage>.Empty),
            RecentQueries = await _db.Queries
                .Find(FilterDefinition<Query>.Empty)
                .SortByDescending(query => query.CreatedAt)
                .Limit(5)
                .ToListAsync(),
        });
    }
}
