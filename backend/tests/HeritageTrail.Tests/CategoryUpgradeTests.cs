using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;
using Xunit.Abstractions;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class CategoryUpgradeTests(TestAppFactory factory, ITestOutputHelper log) : IntegrationTest(factory)
{
    [Fact]
    public async Task UpgradeCategories_DuplicateNames_PreservesSiteLink()
    {
        var settings = _factory.Services.GetRequiredService<HeritageTrail.Web.Configuration.EnvironmentConfig>()
            with { Database = "heritagetrail_test_legacy_" + Guid.NewGuid().ToString("N") };
        var db = new HeritageTrail.Web.Infrastructure.Persistence.MongoContext(settings);
        try
        {
            var upper = new Category { Name = "Temples" };
            var lower = new Category { Name = "temples" };
            var site = new HeritageSite { Slug = "old-temple", Name = "Old Temple", Category = lower.Name };
            await db.Categories.InsertManyAsync([upper,lower]);
            await db.Sites.InsertOneAsync(site);
            await db.EnsureIndexesAsync();
            await db.EnsureIndexesAsync();
            var surviving = await db.Categories.Find(FilterDefinition<Category>.Empty).SingleAsync();
            var current = await db.Sites.Find(s => s.Id == site.Id).SingleAsync();
            var list = new SitesService(db);
            var response = await list.List(surviving.Name,null);
            var total = System.Text.Json.JsonSerializer.SerializeToElement(response.Value).GetProperty("total").GetInt32();
            var deletion = await new AdminCategoriesService(db).DeleteAsync(surviving.Id);
            log.WriteLine($"after two startups: survivor={surviving.Name}, site={current.Category}, filtered={total}, deleteSurvivor={deletion.Outcome}");
            Assert.Equal(1, total);
            Assert.NotEqual(Outcome.Success, deletion.Outcome);
        }
        finally { await db.Database.Client.DropDatabaseAsync(settings.Database); }
    }

    [Fact]
    public async Task UpgradeCategories_AmbiguousLinks_RollsBackAndAllowsRetry()
    {
        var settings = _factory.Services.GetRequiredService<HeritageTrail.Web.Configuration.EnvironmentConfig>()
            with { Database = "heritagetrail_test_links_" + Guid.NewGuid().ToString("N") };
        var db = new HeritageTrail.Web.Infrastructure.Persistence.MongoContext(settings);
        try
        {
            var canonical = new Category { Name = "Forts" };
            await db.Categories.InsertManyAsync([canonical, new Category { Name = " forts " }]);
            await db.Sites.InsertManyAsync([new HeritageSite { Slug = "first", Category = " forts " },
                new HeritageSite { Slug = "second", Category = "Unknown" }]);
            await Assert.ThrowsAsync<InvalidOperationException>(db.EnsureIndexesAsync);
            Assert.Equal(2L, await db.Categories.CountDocumentsAsync(_ => true));
            Assert.Equal(" forts ", (await db.Sites.Find(s => s.Slug == "first").SingleAsync()).Category);
            await db.Categories.InsertOneAsync(new Category { Name = "Unknown" });
            await db.EnsureIndexesAsync();
            var first = await db.Sites.Find(s => s.Slug == "first").SingleAsync();
            Assert.Equal("Forts", first.Category);
            Assert.Equal(canonical.Id, first.CategoryId);
            await db.EnsureIndexesAsync();
            Assert.Equal(first.Revision, (await db.Sites.Find(s => s.Id == first.Id).SingleAsync()).Revision);
        }
        finally { await db.Database.Client.DropDatabaseAsync(settings.Database); }
    }
}
