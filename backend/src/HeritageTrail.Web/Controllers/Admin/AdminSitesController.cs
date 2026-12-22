using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models.Forms;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminSitesController(AdminSitesService service) : AdminControllerBase("Sites")
{
    [HttpGet("/admin/sites")]
    public async Task<IActionResult> Sites() => View(await service.ListAsync(associated: false));

    [HttpGet("/admin/locations")]
    public async Task<IActionResult> Locations() => View(await service.ListAsync(associated: true));

    [HttpGet("/admin/sites/new")]
    public async Task<IActionResult> SiteNew() => View("SiteEdit", await service.FormAsync());

    [HttpGet("/admin/locations/new")]
    public async Task<IActionResult> LocationNew() => View("SiteEdit", await service.FormAsync(associated: true));

    [HttpGet("/admin/sites/{id}/edit")]
    public async Task<IActionResult> SiteEdit(string id)
    {
        if (!IsValidId(id)) return NotFound();
        var item = await service.FindAsync(id);
        if (item is null) return NotFound();
        return View("SiteEdit", await service.FormAsync(SiteInput.FromSite(item)));
    }

    [HttpPost("/admin/sites")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SiteSave([FromForm] SiteInput input)
    {
        CheckEditForm(input.Id, input.Revision,
            nameof(input.Slug), nameof(input.Region), nameof(input.CulturalBackground),
            nameof(input.Story), nameof(input.FactsText), nameof(input.Video),
            nameof(input.ExplainerVideo), nameof(input.TimelineText), nameof(input.QuoteText),
            nameof(input.GuideName), nameof(input.Lat), nameof(input.Lon),
            nameof(input.IsAssociated));
        if (!ModelState.IsValid) return View("SiteEdit", await service.FormAsync(input));

        var result = await service.SaveAsync(input);
        // Preserve the unsaved text even if another editor deleted the record.
        if (result.Outcome == Outcome.Missing)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            ModelState.AddModelError("", "This record no longer exists. Copy your draft before leaving this page.");
            return View("SiteEdit", await service.FormAsync(input));
        }
        if (result.Outcome is Outcome.Invalid or Outcome.Conflict)
        {
            if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
            ModelState.AddModelError(result.Field, result.Message);
            return View("SiteEdit", await service.FormAsync(input));
        }

        TempData["Notice"] = string.IsNullOrWhiteSpace(input.Id)
            ? (input.IsAssociated ? "Location added." : "Site created.")
            : (input.IsAssociated ? "Location updated." : "Site updated.");
        return RedirectToAction(input.IsAssociated ? nameof(Locations) : nameof(Sites));
    }

    /// <summary>POST /admin/sites/{id}/delete — deletes a site and its uploaded images when no programmes depend on it.</summary>
    [HttpPost("/admin/sites/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SiteDelete(string id, [FromForm] long? revision)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Sites));
        var (associated, result) = await service.DeleteAsync(id, revision);
        return Finish(result, associated ? nameof(Locations) : nameof(Sites));
    }
}
