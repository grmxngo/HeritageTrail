using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

public sealed class AdminCategoriesService(IHeritageTrailDb db)
{
    public async Task<AdminCategories> ListAsync()
    {
        var categories = await db.Categories.Find(FilterDefinition<Category>.Empty).ToListAsync();
        var names = await db.Sites.Find(FilterDefinition<HeritageSite>.Empty).Project(s => s.Category).ToListAsync();
        return new AdminCategories
        {
            Categories = categories,
            Counts = names.CountBy(name => name).ToDictionary(),
        };
    }

    public async Task<EditResult> AddAsync(string name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
            return EditResult.Error("Enter a name for the category.");
        if (trimmed.Length > 40)
            return EditResult.Error("Category names must be 40 characters or fewer.");

        var existing = await db.Categories.Find(FilterDefinition<Category>.Empty).Project(c => c.Name).ToListAsync();
        if (existing.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            return EditResult.Error($"The category \"{trimmed}\" already exists.");

        try
        {
            await db.Categories.InsertOneAsync(new Category { Name = trimmed });
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            return EditResult.Error($"The category \"{trimmed}\" already exists.");
        }

        return EditResult.Notice("Category added.");
    }

    public Task<EditResult> DeleteAsync(string id) => db.CatalogueWriteAsync(async session =>
    {
        var category = await db.Categories.Find(session, c => c.Id == id).FirstOrDefaultAsync();
        if (category is null) return EditResult.Missing;

        var inUse = await db.Sites.Find(session, s => s.CategoryId == category.Id || s.Category == category.Name).AnyAsync();
        if (inUse)
            return EditResult.Error($"Cannot delete \"{category.Name}\" — sites still use this category.");

        await db.Categories.DeleteOneAsync(session, c => c.Id == id);
        return EditResult.Notice("Category deleted.");
    });
}
