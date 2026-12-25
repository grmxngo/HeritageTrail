using System.Security.Cryptography;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Application.Sites;
using Microsoft.AspNetCore.Identity;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Infrastructure.Persistence;

public static class SeedService
{
    private const string BatchId = "initial";

    /// <summary>
    /// Fills an empty database, or upgrades the records of an earlier version. It is safe to run at every start.
    /// </summary>
    public static async Task RunAsync(MongoContext db, EnvironmentConfig config, ILogger logger, IWebHostEnvironment env)
    {
        await db.EnsureIndexesAsync();
        if (config.SeedMode == "None")
        {
            await UpgradeHomepageAsync(db, env);
            await UpgradeSearchAsync(db, env, logger);
            return;
        }

        // Keep first-launch imports resumable across restarts. Reuse the exact IDs,
        // dates and password hashes of an interrupted first run.
        var pending = db.Database.GetCollection<BsonDocument>("pendingSeed");
        var key = new BsonDocument("_id", BatchId);
        var interrupted = await pending.Find(key).FirstOrDefaultAsync();
        if (interrupted != null)
        {
            logger.LogWarning("Resuming interrupted initial load of {Database}", db.DatabaseName);
            await ApplyAsync(db, interrupted);
        }
        if (interrupted != null || await db.Users.Find(FilterDefinition<User>.Empty).AnyAsync())
        {
            await UpgradePublicationAsync(db, env);
            await UpgradeHomepageAsync(db, env);
            await UpgradeSearchAsync(db, env, logger);
            // Upgrade only the original About placeholders, preserving staff edits and custom images.
            foreach (var page in SeedContent.AboutDefaults(env))
            {
                var oldPath = $"/images/about/{page.Slug}.jpg";
                if (page.HeroImage == oldPath) continue;
                await db.AboutPages.UpdateOneAsync(EditRevision.Matches<AboutPage>(0) &
                    Builders<AboutPage>.Filter.Where(p => p.Slug == page.Slug && p.HeroImage == oldPath),
                    Builders<AboutPage>.Update.Set(p => p.HeroImage, page.HeroImage));
            }
            return;
        }

        var admin = CreateAdmin();
        var content = SeedContent.Load(env);
        foreach (var site in content.Sites)
            site.CategoryId = content.Categories.Single(c => c.Name == site.Category).Id;
        var batch = new BsonDocument
        {
            { "_id", BatchId },
            { "categories", Rows(content.Categories) },
            { "sites", Rows(content.Sites) },
            { "events", Rows(content.Events) },
            { "gallery", Rows(content.Gallery) },
            { "aboutPages", Rows(content.AboutPages) },
            { "contactInfos", Rows(new[] { content.Contact }) },
            { "queries", Rows(content.Activity.Queries) },
            { "contactMessages", Rows(content.Activity.Messages) },
            { "interests", Rows(content.Activity.Interests) },
            // Existing installations use the presence of users to mark a completed seed.
            { "users", Rows(content.Activity.Members.Prepend(admin)) }
        };

        await pending.InsertOneAsync(batch);
        await ApplyAsync(db, batch);
        logger.LogInformation("Seed complete: {Sites} sites, {Events} events", content.Sites.Length, content.Events.Length);
    }

    // A data upgrade, independent of importing sample content. Never guess from a substring.
    private static async Task UpgradeSearchAsync(MongoContext db, IWebHostEnvironment env, ILogger logger)
    {
        // Older versions kept "đ" in the search text, so typing "den" did not find "Đền".
        var pending = await db.Sites.Find(s => s.SearchText == null || s.SearchText.Contains("đ")).ToListAsync();
        if (pending.Count == 0) return;
        var known = SeedContent.SiteDefaults(env).ToDictionary(s => s.Slug);
        foreach (var site in pending)
        {
            var code = site.CountryCode;
            var region = site.Region;
            if (code is null && known.TryGetValue(site.Slug, out var original) && original.Location == site.Location)
            {
                code = original.CountryCode;
                region ??= original.Region;
            }
            if (code is null)
                logger.LogWarning("Country needs staff review for site {Slug}", site.Slug);
            await db.Sites.UpdateOneAsync(EditRevision.Matches<HeritageSite>(site.Revision) &
                Builders<HeritageSite>.Filter.Where(s => s.Id == site.Id && s.SearchText == site.SearchText),
                Builders<HeritageSite>.Update.Set(s => s.CountryCode, code)
                    .Set(s => s.Region, region)
                    .Set(s => s.SearchText, SiteSearch.Text(site.Name, site.Location, code, region)).Inc(s => s.Revision, 1));
        }
    }

    // Older versions kept the homepage places in the website's source. Copy them once: afterwards every
    // site has the field, so a later choice, or an empty one, survives a restart.
    private static async Task UpgradeHomepageAsync(MongoContext db, IWebHostEnvironment env)
    {
        // An ordinary start writes nothing.
        if (await db.Sites.Find(Builders<HeritageSite>.Filter.Exists(s => s.HomePlace)).AnyAsync()) return;
        await db.CatalogueWriteAsync(async session =>
        {
            await db.Sites.UpdateManyAsync(session, FilterDefinition<HeritageSite>.Empty,
                Builders<HeritageSite>.Update.Set(s => s.HomePlace, null));
            foreach (var original in SeedContent.SiteDefaults(env).Where(s => s.HomePlace is not null))
                await db.Sites.UpdateOneAsync(session, s => s.Slug == original.Slug,
                    Builders<HeritageSite>.Update.Set(s => s.HomePlace, original.HomePlace));
            return true;
        });
    }

    // Only backfill recognizable, untouched seed rows. User edits and cleared meetings must survive restart.
    private static async Task UpgradePublicationAsync(MongoContext db, IWebHostEnvironment env)
    {
        var defaults = SeedContent.Load(env);
        var sites = defaults.Sites.ToDictionary(s => s.Slug);
        foreach (var site in await db.Sites.Find(s => s.CoverImage == null).ToListAsync())
        {
            if (site.Revision != 0 || !sites.TryGetValue(site.Slug, out var original) ||
                original.CoverImage is null || !site.Images.SequenceEqual(original.Images)) continue;
            await db.Sites.UpdateOneAsync(EditRevision.Matches<HeritageSite>(0) &
                Builders<HeritageSite>.Filter.Where(s => s.Id == site.Id && s.CoverImage == null),
                Builders<HeritageSite>.Update.Set(s => s.CoverImage, original.CoverImage).Inc(s => s.Revision, 1));
        }

        foreach (var original in defaults.Events.Where(e => e.MeetingDate.HasValue))
        {
            var ev = await db.Events.Find(e => e.Slug == original.Slug).FirstOrDefaultAsync();
            if (ev is null || ev.Revision != 0 || ev.MeetingDate is not null ||
                ev.TimeZone != original.TimeZone || !ev.Itinerary.SequenceEqual(original.Itinerary)) continue;
            var start = VenueTimeZones.Local(ev.StartDate, ev.TimeZone);
            if (start.TimeOfDay != VenueTimeZones.Local(original.StartDate, original.TimeZone).TimeOfDay) continue;
            var meeting = VenueTimeZones.Local(original.MeetingDate!.Value, ev.TimeZone);
            var arrival = VenueTimeZones.ToUtc(start.Date.Add(meeting.TimeOfDay), TimeZoneInfo.FindSystemTimeZoneById(ev.TimeZone));
            await db.Events.UpdateOneAsync(EditRevision.Matches<Event>(0) &
                Builders<Event>.Filter.Where(e => e.Id == ev.Id && e.MeetingDate == null),
                Builders<Event>.Update.Set(e => e.MeetingDate, arrival).Inc(e => e.Revision, 1));
        }
    }

    // Stores typed records as plain documents inside the pending import.
    private static BsonArray Rows<T>(IEnumerable<T> items) =>
        new(items.Select(item => item.ToBsonDocument()));

    // Creates the first administrator from the settings, or with a random password kept in the data folder.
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
