using HeritageTrail.Web.Application.Content;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>First page after an administrator logs in.</summary>
public sealed class AdminDashboardController(AdminDashboardService service) : AdminControllerBase("Dashboard")
{
    /// <summary>Shows totals and the newest queries.</summary>
    [HttpGet("/admin")]
    public async Task<IActionResult> Index() =>
        View(await service.LoadAsync());
}
