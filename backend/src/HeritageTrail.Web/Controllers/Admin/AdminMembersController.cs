using HeritageTrail.Web.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminMembersController(AdminMembersService service) : AdminControllerBase("Members")
{
    [HttpGet("/admin/members")]
    public async Task<IActionResult> Members(string? q) =>
        View(await service.ListAsync(q));
}
