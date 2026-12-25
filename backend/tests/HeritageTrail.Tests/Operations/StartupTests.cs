using System.Net;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Content;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>Starting on an empty, half-filled or older database, and staying usable when a part fails.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class StartupTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private async Task WithDatabaseAsync(Func<MongoContext, Func<string, Task>, Task> test)
    {
        var settings = _factory.Services.GetRequiredService<EnvironmentConfig>()
            with { Database = "heritagetrail_test_start_" + Guid.NewGuid().ToString("N")[..12] };
        var db = new MongoContext(settings);
        var env = _factory.Services.GetRequiredService<IWebHostEnvironment>();
        try { await test(db, mode => SeedService.RunAsync(db, settings with { SeedMode = mode }, NullLogger.Instance, env)); }
        finally { await db.Database.Client.DropDatabaseAsync(settings.Database); }
    }

    [Fact]
    public async Task Health_RunningDatabase_ReportsOk()
    {
        var health = Json(await _client.GetStringAsync("/healthz")).RootElement;
        Assert.Equal("ok", health.GetProperty("status").GetString());
        Assert.Equal(_db.DatabaseName, health.GetProperty("database").GetString());
    }

    [Fact]
    public Task Seed_SecondStart_AddsNothingAndKeepsStaffEdits() => WithDatabaseAsync(async (db, start) =>
    {
        await start("Once");
        var sites = await db.Sites.CountDocumentsAsync(_ => true);
        Assert.Equal(TestData.Seed("sites.json").GetArrayLength(), sites);
        await db.Sites.UpdateOneAsync(s => s.Slug == "petra", Builders<HeritageSite>.Update.Set(s => s.Name, "Petra (edited)"));
        await db.Events.DeleteOneAsync(e => e.Slug == "temple-walk-angkor");
        await start("Once");
        Assert.Equal(sites, await db.Sites.CountDocumentsAsync(_ => true));
        Assert.Equal("Petra (edited)", (await db.Sites.Find(s => s.Slug == "petra").SingleAsync()).Name);
        Assert.False(await db.Events.Find(e => e.Slug == "temple-walk-angkor").AnyAsync());
        Assert.Equal(1, await db.Users.CountDocumentsAsync(u => u.Role == DomainContracts.AdminRole));
    });

    [Fact]
    public Task Seed_ModeNone_LeavesAnEmptyDatabaseEmpty() => WithDatabaseAsync(async (db, start) =>
    {
        await start("None");
        Assert.Equal(0, await db.Sites.CountDocumentsAsync(_ => true));
        Assert.Equal(0, await db.Users.CountDocumentsAsync(_ => true));
    });

    [Fact]
    public Task Seed_InterruptedFirstStart_IsFinishedOnTheNextOne() => WithDatabaseAsync(async (db, start) =>
    {
        // The batch was recorded but the process stopped after writing one category.
        var category = new BsonDocument { { "_id", ObjectId.GenerateNewId() }, { "Name", "Temples" } };
        var user = new User { Name = "Admin", Email = "admin@heritagetrail.local", Role = DomainContracts.AdminRole }.ToBsonDocument();
        await db.Database.GetCollection<BsonDocument>("categories").InsertOneAsync(category);
        await db.Database.GetCollection<BsonDocument>("pendingSeed").InsertOneAsync(new BsonDocument
        {
            { "_id", "initial" }, { "categories", new BsonArray { category } }, { "users", new BsonArray { user } }
        });
        await start("Once");
        Assert.Equal(1, await db.Categories.CountDocumentsAsync(_ => true));
        Assert.Equal(1, await db.Users.CountDocumentsAsync(_ => true));
        Assert.Equal(0, await db.Database.GetCollection<BsonDocument>("pendingSeed").CountDocumentsAsync(new BsonDocument()));
    });

    [Fact]
    public Task Upgrade_OlderRows_RegainCoverArrivalAndSearchWithoutTouchingEdits() => WithDatabaseAsync(async (db, start) =>
    {
        await start("Once");
        var walk = await db.Events.Find(e => e.MeetingDate != null).FirstAsync();
        await db.Events.UpdateOneAsync(e => e.Id == walk.Id, Builders<Event>.Update.Set(e => e.MeetingDate, null));
        await db.Sites.UpdateOneAsync(s => s.Slug == "petra", Builders<HeritageSite>.Update
            .Set(s => s.CoverImage, null).Set(s => s.SearchText, null).Set(s => s.CountryCode, null));
        await db.Sites.UpdateOneAsync(s => s.Slug == "angkor-wat", Builders<HeritageSite>.Update
            .Set(s => s.CoverImage, null).Set(s => s.Revision, 4));
        await start("Once");
        Assert.Equal(walk.MeetingDate, (await db.Events.Find(e => e.Id == walk.Id).SingleAsync()).MeetingDate);
        var petra = await db.Sites.Find(s => s.Slug == "petra").SingleAsync();
        Assert.Equal("JO", petra.CountryCode);
        Assert.NotNull(petra.CoverImage);
        Assert.StartsWith("petra", petra.SearchText);
        Assert.Null((await db.Sites.Find(s => s.Slug == "angkor-wat").SingleAsync()).CoverImage);
    });

    [Theory]
    [InlineData("Once")]
    [InlineData("None")]
    public Task Upgrade_OlderCatalogue_ReceivesTheHomepagePlacesOnce(string mode) => WithDatabaseAsync(async (db, start) =>
    {
        await start("Once");
        var original = await HomepageAsync(db);
        Assert.Equal(["itsukushima-shrine", "petra", "hue-imperial-city", "angkor-wat"], original);
        var revisions = await db.Sites.Find(_ => true).SortBy(s => s.Id).Project(s => s.Revision).ToListAsync();
        await db.Sites.UpdateManyAsync(_ => true, Builders<HeritageSite>.Update.Unset(s => s.HomePlace));

        await start(mode);
        Assert.Equal(original, await HomepageAsync(db));
        Assert.Equal(revisions, await db.Sites.Find(_ => true).SortBy(s => s.Id).Project(s => s.Revision).ToListAsync());

        // Neither a smaller choice nor an empty one is filled again.
        await db.Sites.DeleteOneAsync(s => s.Slug == "petra");
        await start(mode);
        Assert.Equal(["itsukushima-shrine", "hue-imperial-city", "angkor-wat"], await HomepageAsync(db));
        await db.Sites.DeleteManyAsync(s => s.HomePlace != null);
        await start(mode);
        Assert.Empty(await HomepageAsync(db));
    });

    private static Task<List<string>> HomepageAsync(MongoContext db) =>
        db.Sites.Find(s => s.HomePlace != null).SortBy(s => s.HomePlace).Project(s => s.Slug).ToListAsync();

    [Theory]
    [InlineData("short", "admin@heritagetrail.local")]
    [InlineData("long-enough-password", "not-an-email")]
    public Task FirstStart_WeakAdministrator_StopsBeforeAnythingIsSaved(string password, string email) =>
        WithDatabaseAsync(async (db, start) =>
        {
            var before = (Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD"), Environment.GetEnvironmentVariable("HT_ADMIN_EMAIL"));
            try
            {
                Environment.SetEnvironmentVariable("HT_ADMIN_PASSWORD", password);
                Environment.SetEnvironmentVariable("HT_ADMIN_EMAIL", email);
                await Assert.ThrowsAsync<InvalidOperationException>(() => start("Once"));
                Assert.Equal(0, await db.Users.CountDocumentsAsync(_ => true));
            }
            finally
            {
                Environment.SetEnvironmentVariable("HT_ADMIN_PASSWORD", before.Item1);
                Environment.SetEnvironmentVariable("HT_ADMIN_EMAIL", before.Item2);
            }
        });

    [Fact]
    public Task FirstStart_NoPasswordChosen_WritesARandomOneToThePrivateKeyFolder() => WithDatabaseAsync(async (db, start) =>
    {
        var before = Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD");
        try
        {
            Environment.SetEnvironmentVariable("HT_ADMIN_PASSWORD", null);
            await start("Once");
            var file = Path.Combine(WorkspacePaths.DataRoot, "keys", "initial-admin-password");
            var password = (await File.ReadAllTextAsync(file)).Trim();
            Assert.Equal(48, password.Length);
            Assert.NotNull(await new HeritageTrail.Web.Application.Authentication.AuthService(db)
                .ValidateAsync(TestAppFactory.AdminEmail, password));
        }
        finally { Environment.SetEnvironmentVariable("HT_ADMIN_PASSWORD", before); }
    });

    [Fact]
    public Task ContactDetails_TwoFirstSaves_KeepExactlyOneOffice() => WithDatabaseAsync(async (db, start) =>
    {
        await start("None");
        var service = new AdminContactService(db);
        var results = await Task.WhenAll(Enumerable.Range(1, 6).Select(i =>
            service.SaveAsync($"{i} Street", "", "office@example.test", "", 0)));
        Assert.Single(results, r => r.Outcome == Outcome.Success);
        Assert.Equal(1, await db.ContactInfos.CountDocumentsAsync(_ => true));
    });

    [Fact]
    public async Task Api_DatabaseFailure_ShowsAPlainMessageWithoutDetails()
    {
        using var broken = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<ContentService>(_ => throw new InvalidOperationException("secret connection text"))));
        using var visitor = broken.CreateClient();
        using var response = await visitor.GetAsync("/api/v1/about");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("{\"error\":\"An unexpected error occurred. Please try again.\"}", await response.BodyAsync());
    }

    private sealed class BrokenMail : IEmailSender
    {
        public Task<string> SendAsync(string to, string subject, string body) => throw new TimeoutException();
    }

    [Fact]
    public async Task QuestionReply_MailDown_KeepsTheAnswerAndTellsStaff()
    {
        var question = new MemberQuery { UserId = await TestMemberIdAsync(), Subject = "Parking", Message = "Where?" };
        await _db.Queries.InsertOneAsync(question);
        try
        {
            var service = new AdminQueriesService(_db, new BrokenMail(), _factory.Services.GetRequiredService<HeritageTrail.Web.Configuration.EnvironmentConfig>(), NullLogger<AdminQueriesService>.Instance);
            var result = await service.ReplyAsync(question.Id, "Behind the gate", 0);
            Assert.Contains("could not be sent", result.Message);
            Assert.Equal("Behind the gate", (await _db.Queries.Find(q => q.Id == question.Id).SingleAsync()).Reply);
        }
        finally { await _db.Queries.DeleteManyAsync(q => q.Id == question.Id); }
    }
}
