using HeritageTrail.Web.Application.Accounts;
using Microsoft.AspNetCore.Mvc;
using HeritageTrail.Web.Application.Common;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>Admin page that lists registered members.</summary>
public sealed class AdminMembersController(AdminMembersService service) : AdminControllerBase("Members")
{
    [HttpPost("/admin/members/{id}/role")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Role(string id, [FromForm] string role)
    {
        if (!IsValidId(id) || role is not (DomainContracts.MemberRole or DomainContracts.CoordinatorRole))
            return BadRequest();
        return Finish(await service.ChangeRoleAsync(id, role), nameof(Members));
    }

    /// <summary>Shows members, filtered by name or email when q is given.</summary>
    [HttpGet("/admin/members")]
    public async Task<IActionResult> Members(string? q) =>
        View(await service.ListAsync(q));
}
