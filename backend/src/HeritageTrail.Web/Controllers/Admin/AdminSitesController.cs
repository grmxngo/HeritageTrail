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
    public async Task<IActionResult> SiteSave(SiteInput input)
    {
        if (!ModelState.IsValid) return View("SiteEdit", await service.FormAsync(input));

        var result = await service.SaveAsync(input);
        if (result.Outcome == Outcome.Missing) return NotFound();
        if (result.Outcome == Outcome.Invalid)
        {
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
    public async Task<IActionResult> SiteDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Sites));
        var (site, inUse) = await service.DeleteAsync(id);
        if (site is null) return RedirectToAction(nameof(Sites));
        if (inUse)
            TempData["Error"] = $"Cannot delete \"{site.Name}\" — programmes still take place at this site.";
        else
            TempData["Notice"] = site.IsAssociated ? "Location deleted." : "Site deleted.";
        return RedirectToAction(site.IsAssociated ? nameof(Locations) : nameof(Sites));
    }
}
