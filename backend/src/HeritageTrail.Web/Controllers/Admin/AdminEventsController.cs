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
    public async Task<IActionResult> EventSave(EventInput input)
    {
        if (!ModelState.IsValid) return View("EventEdit", await service.FormAsync(input));

        var result = await service.SaveAsync(input);
        if (result.Outcome == Outcome.Missing) return NotFound();
        if (result.Outcome == Outcome.Invalid)
        {
            ModelState.AddModelError(result.Field, result.Message);
            return View("EventEdit", await service.FormAsync(input));
        }

        TempData["Notice"] = string.IsNullOrWhiteSpace(input.Id) ? "Programme created." : "Programme updated.";
        return RedirectToAction(nameof(Events));
    }

    /// <summary>POST /admin/events/{id}/delete — removes a programme and its interest records.</summary>
    [HttpPost("/admin/events/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EventDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Events));
        if (await service.DeleteAsync(id)) TempData["Notice"] = "Programme deleted.";
        return RedirectToAction(nameof(Events));
    }
}
