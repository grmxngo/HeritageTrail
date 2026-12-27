using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>Admin pages for registered members: the list, one member, and locking an account.</summary>
public sealed class AdminMembersController(AdminMembersService service) : AdminControllerBase("Members")
{
    /// <summary>Gives or removes coordinator access.</summary>
    [HttpPost("/admin/members/{id}/role")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Role(string id, [FromForm] string role)
    {
        if (!IsValidId(id) || role is not (DomainContracts.MemberRole or DomainContracts.CoordinatorRole))
            return BadRequest();
        return Back(await service.ChangeRoleAsync(id, role), id);
    }

    /// <summary>Shows members, filtered by name or email (q) and by open or locked accounts (status).</summary>
    [HttpGet("/admin/members")]
    public async Task<IActionResult> Members(string? q, string? status, string? role, int page = 1) =>
        View(await service.ListAsync(q, status, role, page));

    /// <summary>Shows the profile, programmes, queries and invitations of one member.</summary>
    [HttpGet("/admin/members/{id}")]
    public async Task<IActionResult> Member(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var member = await service.FindAsync(id);
        return member is null ? NotFound() : View(member);
    }

    /// <summary>Locks the account of a member. The reason is shown to the member.</summary>
    [HttpPost("/admin/members/{id}/lock")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Lock(string id, [FromForm] string? reason) =>
        IsValidId(id) ? Back(await service.LockAsync(id, reason), id) : NotFound();

    /// <summary>Opens a locked account again.</summary>
    [HttpPost("/admin/members/{id}/unlock")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlock(string id) =>
        IsValidId(id) ? Back(await service.UnlockAsync(id), id) : NotFound();

    private RedirectToActionResult Back(EditResult result, string id)
    {
        TempData[result.Outcome == Outcome.Success ? "Notice" : "Error"] = result.Message;
        return RedirectToAction(nameof(Member), new { id });
    }
}
