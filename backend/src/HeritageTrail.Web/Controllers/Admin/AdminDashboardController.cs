using HeritageTrail.Web.Application.Content;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminDashboardController(AdminDashboardService service) : AdminControllerBase("Dashboard")
{
    [HttpGet("/admin")]
    public async Task<IActionResult> Index() =>
        View(await service.LoadAsync());
}
