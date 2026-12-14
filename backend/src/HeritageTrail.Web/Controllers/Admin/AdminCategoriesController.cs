using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → the category list behind "Heritage Sites: the list or other category … Forts, Palaces, Museums,
/// Temples, Monuments". Categories can be added and deleted; a category that still has sites cannot be deleted.
/// </summary>
public sealed class AdminCategoriesController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;

    public AdminCategoriesController(IHeritageTrailDb db) : base("Categories")
    {
        _db = db;
    }

    /// <summary>GET /admin/categories — every category with the number of sites in it.</summary>
    [HttpGet("/admin/categories")]
    public async Task<IActionResult> Categories()
    {
        var categories = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        var sites = await _db.Sites.Find(FilterDefinition<HeritageSite>.Empty).ToListAsync();
        return View(new AdminCategories
        {
            Categories = categories,
            Counts = sites.GroupBy(site => site.Category).ToDictionary(group => group.Key, group => group.Count()),
        });
    }

    /// <summary>POST /admin/categories — adds a category. Names must be unique; the comparison ignores case.</summary>
    [HttpPost("/admin/categories")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryAdd(string name)
    {
        // 1. A name is required and kept short.
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
        {
            TempData["Error"] = "Enter a name for the category.";
            return RedirectToAction(nameof(Categories));
        }
        if (trimmed.Length > 40)
        {
            TempData["Error"] = "Category names must be 40 characters or fewer.";
            return RedirectToAction(nameof(Categories));
        }

        // 2. Refuse a duplicate ("Temples" and "temples" count as the same). The unique, case-insensitive index
        //    on categories is the second line of defence.
        var existing = await _db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        if (existing.Any(c => string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            TempData["Error"] = $"The category \"{trimmed}\" already exists.";
            return RedirectToAction(nameof(Categories));
        }

        try
        {
            await _db.Categories.InsertOneAsync(new Category { Name = trimmed });
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            TempData["Error"] = $"The category \"{trimmed}\" already exists.";
            return RedirectToAction(nameof(Categories));
        }

        TempData["Notice"] = "Category added.";
        return RedirectToAction(nameof(Categories));
    }

    /// <summary>POST /admin/categories/{id}/delete — deletes a category that no site uses any more.</summary>
    [HttpPost("/admin/categories/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Categories));
        var category = await _db.Categories.Find(c => c.Id == id).FirstOrDefaultAsync();
        if (category is null) return RedirectToAction(nameof(Categories));

        // Sites remember their category by name. Deleting a category that is still in use would leave those
        // sites without one, so the delete is blocked until they have been moved.
        var inUse = await _db.Sites.CountDocumentsAsync(s => s.Category == category.Name) > 0;
        if (inUse)
        {
            TempData["Error"] = $"Cannot delete \"{category.Name}\" — sites still use this category.";
            return RedirectToAction(nameof(Categories));
        }

        await _db.Categories.DeleteOneAsync(c => c.Id == id);
        TempData["Notice"] = "Category deleted.";
        return RedirectToAction(nameof(Categories));
    }
}
