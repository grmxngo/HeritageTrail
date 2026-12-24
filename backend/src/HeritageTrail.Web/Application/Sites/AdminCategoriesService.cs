using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

/// <summary>Manages the site categories, such as Forts and Museums.</summary>
public sealed class AdminCategoriesService(IHeritageTrailDb db)
{
    /// <summary>Lists the categories and how many sites use each one.</summary>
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

    // Adding and renaming use the same rule. Null means that the name is fine.
    private static EditResult? CheckName(string name) =>
        name.Length == 0 ? EditResult.Error("Enter a name for the category.")
        : name.Length > 40 ? EditResult.Error("Category names must be 40 characters or fewer.")
        : null;

    /// <summary>Loads the rename form, or null when the category no longer exists.</summary>
    public async Task<AdminCategoryEdit?> FormAsync(string id, string? name = null, string? original = null)
    {
        var category = await db.Categories.Find(c => c.Id == id).FirstOrDefaultAsync();
        return category is null ? null : new AdminCategoryEdit
        {
            Category = category,
            Name = name ?? category.Name,
            Original = original ?? category.Name,
            SiteCount = await db.Sites.CountDocumentsAsync(s => s.CategoryId == id || s.Category == category.Name)
        };
    }

    /// <summary>Renames a category and every site that uses it, in one transaction.</summary>
    /// <param name="id">The category.</param>
    /// <param name="original">The name shown when the form was opened.</param>
    /// <param name="name">The new name.</param>
    public Task<EditResult> RenameAsync(string id, string? original, string? name)
    {
        var trimmed = Clean(name);
        if (CheckName(trimmed) is { } invalid) return Task.FromResult(invalid);

        return db.CatalogueWriteAsync(async session =>
        {
            var categories = await db.Categories.Find(session, FilterDefinition<Category>.Empty).ToListAsync();
            var category = categories.Find(c => c.Id == id);
            if (category is null) return EditResult.Missing;
            if (category.Name != original) return EditResult.Conflict;
            // Changing only upper and lower case is allowed, so the category itself is left out of the check.
            if (categories.Any(c => c.Id != id && string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
                return EditResult.Error($"The category \"{trimmed}\" already exists.");
            if (trimmed == Clean(category.Name)) return EditResult.Notice("Category renamed.");

            await db.Categories.UpdateOneAsync(session, c => c.Id == id,
                Builders<Category>.Update.Set(c => c.Name, trimmed)
                    .Set(c => c.FormerNames, category.FormerNames.Append(category.Name).Where(former => former != trimmed).Distinct().ToList()));
            // The revision makes a site form that still shows the old name ask for a fresh copy.
            await db.Sites.UpdateManyAsync(session, s => s.CategoryId == id || s.Category == original,
                Builders<HeritageSite>.Update.Set(s => s.Category, trimmed).Set(s => s.CategoryId, id).Inc(s => s.Revision, 1));
            return EditResult.Notice("Category renamed.");
        });
    }

    // One keyboard sends an accented letter as one character, another as two. The database counts them as the same name.
    private static string Clean(string? name) => (name ?? "").Normalize().Trim();

    /// <summary>Adds a category. Names are compared without regard to upper and lower case.</summary>
    public async Task<EditResult> AddAsync(string name)
    {
        var trimmed = Clean(name);
        if (CheckName(trimmed) is { } invalid) return invalid;

        var existing = await db.Categories.Find(FilterDefinition<Category>.Empty).Project(c => c.Name).ToListAsync();
        if (existing.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            return EditResult.Error($"The category \"{trimmed}\" already exists.");

        try
        {
            await db.Categories.InsertOneAsync(new Category { Name = trimmed });
        }
        // Two administrators can add the same name together. The unique index stops the second one.
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            return EditResult.Error($"The category \"{trimmed}\" already exists.");
        }

        return EditResult.Notice("Category added.");
    }

    /// <summary>Deletes a category only when no site uses it.</summary>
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
