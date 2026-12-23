using System.Security.Claims;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace HeritageTrail.Web.Controllers;

[Authorize(Roles = DomainContracts.AdminRole + "," + DomainContracts.CoordinatorRole)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("staff")]
public sealed class StaffController(ProgrammeOperations service) : Controller
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool Admin => User.IsInRole(DomainContracts.AdminRole);

    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        Admin ? Redirect("/admin/events") : View(await service.AssignedAsync(Actor));

    [HttpGet("{id}")]
    public async Task<IActionResult> Programme(string id)
    {
        if (!ObjectId.TryParse(id, out _)) return NotFound();
        var model = await service.DeskAsync(id, Actor, Admin);
        return model is null ? NotFound() : View(model);
    }

    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpPost("{id}/assign")]
    public async Task<IActionResult> Assign(string id, [FromForm] long? revision, [FromForm] string coordinator,
        [FromForm] int minimum, [FromForm] int capacity)
    {
        if (!Valid(id, revision)) return BadRequest();
        return Finish(id, await service.AssignAsync(id, revision!.Value, coordinator, minimum, capacity));
    }

    [Authorize(Roles = DomainContracts.CoordinatorRole)]
    [HttpPost("{id}/attendance")]
    public async Task<IActionResult> Attendance(string id, [FromForm] long? revision, [FromForm] string registration,
        [FromForm] bool? present)
    {
        if (!Valid(id, revision) || !ObjectId.TryParse(registration, out _) || present is null) return BadRequest();
        return Finish(id, await service.CheckAsync(id, Actor, revision!.Value, registration, present.Value));
    }

    [Authorize(Roles = DomainContracts.CoordinatorRole)]
    [HttpPost("{id}/advance")]
    public async Task<IActionResult> Advance(string id, [FromForm] long? revision)
    {
        if (!Valid(id, revision)) return BadRequest();
        return Finish(id, await service.AdvanceAsync(id, Actor, revision!.Value));
    }

    [Authorize(Roles = DomainContracts.CoordinatorRole)]
    [HttpPost("{id}/photos")]
    [RequestSizeLimit(AssetRules.MaxBytes + 65536)]
    public async Task<IActionResult> Submit(string id, [FromForm] long? revision, [FromForm] string caption, IFormFile photo)
    {
        if (!Valid(id, revision) || photo is null) return BadRequest();
        return Finish(id, await service.SubmitAsync(id, Actor, revision!.Value, caption, photo));
    }

    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpGet("{id}/photos/{photo}")]
    public async Task<IActionResult> Preview(string id, string photo)
    {
        if (!ObjectId.TryParse(id, out _) || !ObjectId.TryParse(photo, out _)) return NotFound();
        var pending = await service.PreviewAsync(id, photo);
        return pending is null ? NotFound() : File(pending.WebP, "image/webp");
    }

    [Authorize(Roles = DomainContracts.AdminRole)]
    [HttpPost("{id}/photos/{photo}")]
    public async Task<IActionResult> Review(string id, string photo, [FromForm] string decision)
    {
        if (!ObjectId.TryParse(id, out _) || !ObjectId.TryParse(photo, out _) || decision is not ("publish" or "decline"))
            return BadRequest();
        return Finish(id, await service.ReviewAsync(id, photo, decision == "publish"));
    }

    private bool Valid(string id, long? revision) =>
        ModelState.IsValid && ObjectId.TryParse(id, out _) && revision is >= 0;

    private IActionResult Finish(string id, EditResult result)
    {
        if (result.Outcome == Outcome.Missing) return NotFound();
        TempData[result.Outcome == Outcome.Success ? "Notice" : "Error"] = result.Message;
        return RedirectToAction(nameof(Programme), new { id });
    }
}
