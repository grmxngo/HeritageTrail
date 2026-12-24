using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminQueriesController(AdminQueriesService service) : AdminControllerBase("Queries")
{
    /// <summary>Lists the questions of the members.</summary>
    [HttpGet("/admin/queries")]
    public async Task<IActionResult> Queries() =>
        View(await service.ListAsync());

    /// <summary>Saves the reply to one question. If someone else replied first, the draft is shown again.</summary>
    [HttpPost("/admin/queries/{id}/reply")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QueryReply(string id, string? reply, [FromForm] long? revision)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Queries));
        var result = await service.ReplyAsync(id, reply, revision);
        if (result.Outcome != Outcome.Conflict) return Finish(result, nameof(Queries));

        // Show the rejected text separately so the current answer remains the baseline for edits.
        Response.StatusCode = StatusCodes.Status409Conflict;
        ViewData["DraftReply"] = reply;
        ViewData["DraftId"] = id;
        return View("Queries", await service.ListAsync());
    }
}
