using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models.Forms;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminEventsController(AdminEventsService service) : AdminControllerBase("Events")
{
    [HttpGet("/admin/events")]
    public async Task<IActionResult> Events() => View(await service.ListAsync());

    [HttpGet("/admin/events/new")]
    public async Task<IActionResult> EventNew() => View("EventEdit", await service.FormAsync(new EventInput { TimeZone = "UTC" }));

    [HttpGet("/admin/events/{id}/interested")]
    public async Task<IActionResult> Interested(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var model = await service.InterestedAsync(id);
        return model is null ? NotFound() : View(model);
    }

    [HttpGet("/admin/events/{id}/edit")]
    public async Task<IActionResult> EventEdit(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var item = await service.FindAsync(id);
        if (item is null) return NotFound();
        return View("EventEdit", await service.FormAsync(EventInput.FromEvent(item)));
    }

    [HttpPost("/admin/events")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EventSave([FromForm] EventInput input)
    {
        CheckEditForm(input.Id, input.Revision,
            nameof(input.Slug), nameof(input.SiteId),
            nameof(input.MeetingTime), nameof(input.Venue), nameof(input.GuideName), nameof(input.Description),
            nameof(input.ItineraryText));
        if (!ModelState.IsValid) return View("EventEdit", await service.FormAsync(input));

        var result = await service.SaveAsync(input);
        // Preserve the unsaved text even if another editor deleted the record.
        if (result.Outcome == Outcome.Missing)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            ModelState.AddModelError("", "This record no longer exists. Copy your draft before leaving this page.");
            return View("EventEdit", await service.FormAsync(input));
        }
        if (result.Outcome is Outcome.Invalid or Outcome.Conflict)
        {
            if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
            ModelState.AddModelError(result.Field, result.Message);
            return View("EventEdit", await service.FormAsync(input));
        }

        TempData["Notice"] = string.IsNullOrWhiteSpace(input.Id) ? "Programme created." : "Programme updated.";
        return RedirectToAction(nameof(Events));
    }

    /// <summary>POST /admin/events/{id}/delete — removes a programme and its interest records.</summary>
    [HttpPost("/admin/events/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EventDelete(string id, [FromForm] long? revision)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Events));
        return Finish(await service.DeleteAsync(id, revision), nameof(Events));
    }
}
