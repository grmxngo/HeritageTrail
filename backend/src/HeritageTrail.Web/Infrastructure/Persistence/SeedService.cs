using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Identity;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Infrastructure.Persistence;

public static class SeedService
{
    private const string BatchId = "initial";

    public static async Task RunAsync(MongoContext db, EnvironmentConfig config, ILogger logger, IWebHostEnvironment env)
    {
        await db.EnsureIndexesAsync();
        if (config.SeedMode == "None") return;

        var reset = config.SeedMode == "Reset";
        if (reset && env.IsProduction())
            throw new InvalidOperationException("Reset seeding is disabled in Production.");

        // Standalone MongoDB has no multi-document transactions. Reuse the exact IDs,
        // dates and password hashes of an interrupted first run.
        var pending = db.Database.GetCollection<BsonDocument>("pendingSeed");
        var key = new BsonDocument("_id", BatchId);
        if (!reset)
        {
            var interrupted = await pending.Find(key).FirstOrDefaultAsync();
            if (interrupted != null)
            {
                logger.LogWarning("Resuming interrupted initial load of {Database}", db.DatabaseName);
                await ApplyAsync(db, interrupted);
                return;
            }
            if (await db.Users.Find(FilterDefinition<User>.Empty).AnyAsync()) return;
        }

        // Resolve all files and relationships before any destructive reset.
        var users = CreateUsers();
        var content = SeedContent.Load(env);
        var batch = new BsonDocument
        {
            { "_id", BatchId },
            { "categories", Rows(content.Categories) },
            { "sites", Rows(content.Sites) },
            { "events", Rows(content.Events) },
            { "gallery", Rows(content.Gallery) },
            { "aboutPages", Rows(content.AboutPages) },
            { "contactInfos", Rows(new[] { content.Contact }) },
            // Existing installations use the presence of users to mark a completed seed.
            { "users", Rows(users) }
        };

        if (reset)
        {
            await pending.DeleteOneAsync(key);
            foreach (var collection in batch.Names.Where(name => name != "_id")
                .Concat(["interests", "queries", "invitations", "contactMessages"]))
            {
                await db.Database.DropCollectionAsync(collection);
            }
            await db.EnsureIndexesAsync();
        }

        await pending.InsertOneAsync(batch);
        await ApplyAsync(db, batch);
        logger.LogInformation("Seed complete: {Sites} sites, {Events} events", content.Sites.Length, content.Events.Length);
    }

    private static BsonArray Rows<T>(IEnumerable<T> items) =>
        new(items.Select(item => item.ToBsonDocument()));

    private static List<User> CreateUsers()
    {
        var demoSeed = Environment.GetEnvironmentVariable("HT_DEMO_SEED") == "true";
        var adminEmail = Environment.GetEnvironmentVariable("HT_ADMIN_EMAIL");
        if (string.IsNullOrEmpty(adminEmail)) adminEmail = demoSeed ? "admin@heritagetrail.local" : "";
        var adminPassword = Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD");
        if (string.IsNullOrEmpty(adminPassword)) adminPassword = demoSeed ? "Admin123!" : "";
        if (!InputRules.IsEmail(adminEmail) || adminPassword.Length < (demoSeed ? 8 : 12))
            throw new InvalidOperationException("First launch requires HT_ADMIN_EMAIL and HT_ADMIN_PASSWORD (at least 12 characters), or explicit HT_DEMO_SEED=true for local assessment.");

        var hasher = new PasswordHasher<User>();
        var admin = new User { Name = "HeritageTrail Admin", Email = adminEmail.Trim().ToLowerInvariant(), Role = DomainContracts.AdminRole };
        admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
        var users = new List<User> { admin };
        if (demoSeed)
        {
            var demo = new User { Name = "Demo Visitor", Email = "demo@heritagetrail.local", Role = DomainContracts.MemberRole };
            demo.PasswordHash = hasher.HashPassword(demo, "Demo123!");
            users.Add(demo);
        }
        return users;
    }

    // Write users last even when resuming a batch created by an older release.
    // Replaying an acknowledged write must never overwrite a row or orphan an image.
    private static async Task ApplyAsync(MongoContext db, BsonDocument batch)
    {
        foreach (var name in batch.Names.Where(name => name != "_id").OrderBy(name => name == "users"))
        {
            var target = db.Database.GetCollection<BsonDocument>(name);
            var writes = batch[name].AsBsonArray.Select(item =>
                new UpdateOneModel<BsonDocument>(new BsonDocument("_id", item["_id"]),
                    new BsonDocument("$setOnInsert", item.AsBsonDocument)) { IsUpsert = true });
            await target.BulkWriteAsync(writes);
        }
        await db.Database.GetCollection<BsonDocument>("pendingSeed")
            .DeleteOneAsync(new BsonDocument("_id", batch["_id"]));
    }
}
