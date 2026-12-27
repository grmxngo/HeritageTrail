using System.Globalization;
using MongoDB.Driver;
using HeritageTrail.Web.Application.Abstractions;
using System.Security.Claims;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace HeritageTrail.Web.Controllers;

[Authorize(Roles = DomainContracts.AdminRole + "," + DomainContracts.CoordinatorRole)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("coordinator")]
public sealed class CoordinatorController(ProgrammeOperations service, IHeritageTrailDb db) : Controller
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool Admin => User.IsInRole(DomainContracts.AdminRole);

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (Admin) return Redirect("/admin/events");
        var actor = Actor;
        var assigned = await service.AssignedAsync(actor);
        var assignedIds = assigned.Where(p => p.NowWith is null).Select(p => p.Programme.Id).ToArray();
        ViewBag.Returned = (await db.Stories.Find(s => assignedIds.Contains(s.Id) && s.Note != null && s.PublishedAt == null && !s.Submitted)
            .Project(s => s.Id).ToListAsync()).ToHashSet();
        return View((assigned, await service.WelcomeAsync(actor)));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Programme(string id)
    {
        if (!ObjectId.TryParse(id, out _)) return NotFound();
        // admin.js sends the start of the visit when it reads the page again.
        DateTime? since = DateTime.TryParse(Request.Headers["X-Visit"], CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var visit) ? visit.ToUniversalTime() : null;
        var model = await service.DeskAsync(id, Actor, Admin, since);
        return model is null ? await GoneAsync(id) : View(model);
    }

    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpPost("{id}/assign")]
    public async Task<IActionResult> Assign(string id, [FromForm] string coordinator) =>
        ModelState.IsValid && ObjectId.TryParse(id, out _) ? await BackAsync(id, await service.AssignAsync(id, coordinator)) : BadRequest();

    [HttpPost("{id}/attendance")]
    public async Task<IActionResult> Attendance(string id, [FromForm] string registration, [FromForm] bool? present)
    {
        if (!ModelState.IsValid || !ObjectId.TryParse(id, out _) || !ObjectId.TryParse(registration, out _) || present is null)
            return BadRequest();
        return await BackAsync(id, await service.CheckAsync(id, Actor, Admin, registration, present.Value));
    }

    /// <summary>Closes the programme and its attendance. Open to its coordinator and to an admin.</summary>
    [HttpPost("{id}/finish")]
    public async Task<IActionResult> Finish(string id) =>
        ObjectId.TryParse(id, out _) ? await BackAsync(id, await service.FinishAsync(id, Actor, Admin)) : BadRequest();

    /// <summary>Opens a finished programme again, to correct its attendance.</summary>
    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpPost("{id}/reopen")]
    public async Task<IActionResult> Reopen(string id) =>
        ObjectId.TryParse(id, out _) ? await BackAsync(id, await service.ReopenAsync(id)) : BadRequest();

    /// <summary>Cancels the programme with a reason that its members read.</summary>
    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> Cancel(string id, [FromForm] string? reason) =>
        ObjectId.TryParse(id, out _) ? await BackAsync(id, await service.CancelAsync(id, reason)) : BadRequest();

    // A coordinator can be replaced while the page is open. They go to their list and read why.
    private async Task<IActionResult> GoneAsync(string id)
    {
        if (Admin || !await service.TakenOverAsync(id, Actor)) return NotFound();
        TempData["Error"] = "This programme now has another coordinator.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> BackAsync(string id, EditResult result)
    {
        if (result.Outcome == Outcome.Missing) return await GoneAsync(id);
        TempData[result.Outcome == Outcome.Success ? "Notice" : "Error"] = result.Message;
        return RedirectToAction(nameof(Programme), new { id });
    }
}
