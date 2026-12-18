using HeritageTrail.Web.Application.Sites;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminCategoriesController(AdminCategoriesService service) : AdminControllerBase("Categories")
{
    [HttpGet("/admin/categories")]
    public async Task<IActionResult> Categories() =>
        View(await service.ListAsync());

    [HttpPost("/admin/categories")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryAdd(string name) =>
        Finish(await service.AddAsync(name), nameof(Categories));

    [HttpPost("/admin/categories/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Categories));
        return Finish(await service.DeleteAsync(id), nameof(Categories));
    }
}
