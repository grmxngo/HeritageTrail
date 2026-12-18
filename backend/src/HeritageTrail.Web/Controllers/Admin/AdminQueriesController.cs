using HeritageTrail.Web.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminQueriesController(AdminQueriesService service) : AdminControllerBase("Queries")
{
    [HttpGet("/admin/queries")]
    public async Task<IActionResult> Queries() =>
        View(await service.ListAsync());

    [HttpPost("/admin/queries/{id}/reply")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QueryReply(string id, string? reply)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Queries));
        return Finish(await service.ReplyAsync(id, reply), nameof(Queries));
    }
}
