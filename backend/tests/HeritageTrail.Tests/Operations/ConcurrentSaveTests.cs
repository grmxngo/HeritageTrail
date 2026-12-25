using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>Several people save the same new thing at the same moment. One succeeds, the others are told why not.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class ConcurrentSaveTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const int People = 6;

    // Each call gets its own services, as separate requests do.
    private async Task<EditResult[]> TogetherAsync<TService>(Func<TService, Task<EditResult>> save) where TService : notnull =>
        await Task.WhenAll(Enumerable.Range(0, People).Select(_ => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            return await save(scope.ServiceProvider.GetRequiredService<TService>());
        })));

    private static void AssertOneSaved(EditResult[] results, string message)
    {
        Assert.Single(results, r => r.Outcome == Outcome.Success);
        Assert.All(results.Where(r => r.Outcome != Outcome.Success), r => Assert.Contains(message, r.Message));
    }

    [Fact]
    public async Task Registration_SameAddress_CreatesOneAccount()
    {
        var email = UniqueEmail();
        var results = await Task.WhenAll(Enumerable.Range(0, People).Select(_ => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AuthService>()
                .RegisterAsync("Same person", email, "Password123", null, null, "Student", null);
        })));
        Assert.Single(results, r => r.Item2 is null);
        Assert.All(results.Where(r => r.Item2 is not null), r => Assert.Equal("Email already registered.", r.Item2));
        Assert.Equal(1, await _db.Users.CountDocumentsAsync(u => u.Email == email));
    }

    [Fact]
    public async Task Category_SameName_IsAddedOnce()
    {
        var name = "Harbours " + Guid.NewGuid().ToString("N")[..8];
        try
        {
            AssertOneSaved(await TogetherAsync<AdminCategoriesService>(s => s.AddAsync(name)), "already exists");
            Assert.Equal(1, await _db.Categories.CountDocumentsAsync(c => c.Name == name));
        }
        finally { await _db.Categories.DeleteManyAsync(c => c.Name == name); }
    }

    [Fact]
    public async Task Site_SameAddress_IsPublishedOnce()
    {
        var slug = "race-" + Guid.NewGuid().ToString("N");
        try
        {
            var results = await TogetherAsync<AdminSitesService>(s => s.SaveAsync(new SiteInput
            {
                Name = "Market hall", Slug = slug, Location = "York", CountryCode = "GB", Category = "Temples",
                HistoricalBackground = "Built in 1400", ArchitectureSignificance = "Stone arches",
                CulturalBackground = "A meeting point", ImagesCsv = "/images/sites/petra/img0.jpg"
            }));
            AssertOneSaved(results, "already exists");
            Assert.Equal(1, await _db.Sites.CountDocumentsAsync(s => s.Slug == slug));
        }
        finally { await _db.Sites.DeleteManyAsync(s => s.Slug == slug); }
    }

    [Fact]
    public async Task Programme_SameAddress_IsPublishedOnce()
    {
        var slug = "race-" + Guid.NewGuid().ToString("N");
        try
        {
            var results = await TogetherAsync<AdminEventsService>(s => s.SaveAsync(new EventInput
            {
                Title = "Gate walk", Slug = slug, Type = "walk", Venue = "Gate", Description = "Walk", ItineraryText = "Gate",
                TimeZone = "UTC", StartDate = "2030-03-02T11:00", EndDate = "2030-03-02T12:00"
            }));
            AssertOneSaved(results, "already exists");
            Assert.Equal(1, await _db.Events.CountDocumentsAsync(e => e.Slug == slug));
        }
        finally { await _db.Events.DeleteManyAsync(e => e.Slug == slug); }
    }
}
