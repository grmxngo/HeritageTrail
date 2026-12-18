using System.Security.Cryptography;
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
            }
            if (interrupted != null || await db.Users.Find(FilterDefinition<User>.Empty).AnyAsync())
            {
                // Upgrade only the original About placeholders, preserving staff edits and custom images.
                foreach (var page in SeedContent.AboutDefaults(env))
                {
                    if (page.HeroImage?.StartsWith("/brand/illustrations/", StringComparison.Ordinal) != true) continue;
                    var oldPath = $"/images/about/{page.Slug}.jpg";
                    await db.AboutPages.UpdateOneAsync(p => p.Slug == page.Slug && p.HeroImage == oldPath,
                        Builders<AboutPage>.Update.Set(p => p.HeroImage, page.HeroImage));
                }
                return;
            }
        }

        // Resolve all files and relationships before any destructive reset.
        var admin = CreateAdmin();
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
            { "users", Rows(new[] { admin }) }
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

    private static User CreateAdmin()
    {
        var email = Environment.GetEnvironmentVariable("HT_ADMIN_EMAIL")?.Trim();
        if (string.IsNullOrEmpty(email)) email = "admin@heritagetrail.local";
        if (!InputRules.IsEmail(email)) throw new InvalidOperationException("Invalid HT_ADMIN_EMAIL.");

        var password = Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD");
        if (string.IsNullOrEmpty(password))
        {
            // A fresh installation can start without a shared default password.
            var keys = Directory.CreateDirectory(Path.Combine(WorkspacePaths.DataRoot, "keys"));
            var file = Path.Combine(keys.FullName, "initial-admin-password");
            password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var writer = new StreamWriter(file, options);
            writer.WriteLine(password);
        }
        if (password.Length < 12)
            throw new InvalidOperationException("HT_ADMIN_PASSWORD must be at least 12 characters.");

        var admin = new User { Name = "HeritageTrail Admin", Email = email.ToLowerInvariant(), Role = DomainContracts.AdminRole };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, password);
        return admin;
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
