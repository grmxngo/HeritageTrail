using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>Admin page for site categories.</summary>
public sealed class AdminCategoriesController(AdminCategoriesService service) : AdminControllerBase("Categories")
{
    /// <summary>Shows all categories.</summary>
    [HttpGet("/admin/categories")]
    public async Task<IActionResult> Categories() =>
        View(await service.ListAsync());

    /// <summary>Adds a category.</summary>
    [HttpPost("/admin/categories")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryAdd(string name) =>
        Finish(await service.AddAsync(name), nameof(Categories));

    /// <summary>Shows the form for renaming a category.</summary>
    [HttpGet("/admin/categories/{id}/edit")]
    public async Task<IActionResult> CategoryEdit(string id)
    {
        var form = IsValidId(id) ? await service.FormAsync(id) : null;
        return form is null ? NotFound() : View(form);
    }

    /// <summary>Renames a category and the sites that use it.</summary>
    [HttpPost("/admin/categories/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategorySave(string id, string? original, string? name)
    {
        if (!IsValidId(id)) return NotFound();
        var result = await service.RenameAsync(id, original, name);
        if (result.Outcome == Outcome.Success) return Finish(result, nameof(Categories));

        var form = await service.FormAsync(id, name ?? "", original ?? "");
        if (form is null) return NotFound();
        if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
        ModelState.AddModelError(string.Empty, result.Message);
        return View(nameof(CategoryEdit), form);
    }

    /// <summary>Deletes a category that is not in use.</summary>
    [HttpPost("/admin/categories/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Categories));
        return Finish(await service.DeleteAsync(id), nameof(Categories));
    }
}
