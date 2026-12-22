using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Content;

public sealed class AdminAboutService(IHeritageTrailDb db)
{
    public async Task<AdminAboutPages> ListAsync()
    {
        var pages = await db.AboutPages.Find(FilterDefinition<AboutPage>.Empty).ToListAsync();
        return new AdminAboutPages { Pages = pages };
    }

    public async Task<AboutPage?> FindAsync(string slug) =>
        await db.AboutPages.Find(p => p.Slug == slug).FirstOrDefaultAsync();

    public async Task<EditResult> SaveAsync(AboutPage page, long? revision)
    {
        var title = page.Title.Trim();
        var content = page.Content.Trim();
        if (title.Length == 0 || content.Length == 0)
            return EditResult.Error("Title and content are both required.");
        if (title.Length > 80 || content.Length > 20000)
            return EditResult.Error("Title must be 80 characters or fewer and content 20,000 characters or fewer.");

        // Compare with the revision from the original form, even if the controller just read a newer page.
        var target = Builders<AboutPage>.Filter.Eq(p => p.Id, page.Id) & EditRevision.Matches<AboutPage>(revision);
        var result = await db.AboutPages.UpdateOneAsync(target, Builders<AboutPage>.Update
            .Inc(p => p.Revision, 1).Set(p => p.Title, title).Set(p => p.Content, content));
        return result.MatchedCount == 0 ? EditResult.Conflict : EditResult.Notice("About page updated.");
    }
}
