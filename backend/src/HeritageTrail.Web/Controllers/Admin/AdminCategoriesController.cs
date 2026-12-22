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

    /// <summary>Deletes a category that is not in use.</summary>
    [HttpPost("/admin/categories/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Categories));
        return Finish(await service.DeleteAsync(id), nameof(Categories));
    }
}
