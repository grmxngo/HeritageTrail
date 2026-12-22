using HeritageTrail.Web.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>Admin page that lists registered members.</summary>
public sealed class AdminMembersController(AdminMembersService service) : AdminControllerBase("Members")
{
    /// <summary>Shows members, filtered by name or email when q is given.</summary>
    [HttpGet("/admin/members")]
    public async Task<IActionResult> Members(string? q) =>
        View(await service.ListAsync(q));
}
