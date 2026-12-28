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
        var walk = content.Events.Single(e => e.Slug == "borobudur-sunrise-walk");
        walk.FinishedAt = walk.EndDate;
        var stories = new Story[]
        {
            new() { Id = "reading-a-relief", Title = "Reading a relief one gesture at a time",
                Intro = "Try a slower way to look at a carved wall, starting with a single hand.",
                Body = "Choose a figure near the edge of a scene. Look at the fingers before you look at the face. Is the hand holding something, pointing to another figure or resting at its side? Follow its direction until you find the next figure.\n\nNow step back. Look for a gesture repeated further along the wall. A small change in the angle of a wrist can be easier to notice on the second pass. Compare your reading with the site caption before deciding what the scene represents." },
            new() { Id = "angkor-from-the-causeway", SiteId = content.Sites.Single(s => s.Slug == "angkor-wat").Id,
                Title = "How the view of Angkor Wat changes on foot",
                Intro = "The familiar outline of the towers looks different a few steps off the central axis.",
                Body = "Start on the western approach and look for the gaps between the towers. From the centre of the causeway some of the towers overlap. A short walk to one side separates their outlines.\n\nUse the edges of the entrance as a frame. As you move closer, the gateway hides parts of the temple and the proportions change again. Try drawing the skyline twice, once before the gateway and once beyond it." },
            new() { Id = walk.Id, EventId = walk.Id, Title = "First light on the terraces of Borobudur",
                Intro = "A sample field report from the sunrise walk.",
                Body = "We paused on the approach to watch the first shadows settle across the stone. From a distance the terraces looked like continuous bands. Up close, the joints between blocks became the easiest lines to follow.\n\nAt the end of the walk we compared sketches. The drawings made from below showed the stepped outline most clearly. Those made closer to the stone picked out the texture of individual blocks." }
        };
        foreach (var story in stories)
        {
            story.Author = "HeritageTrail editors";
            story.PublishedAt = DateTime.UtcNow;
        }
        if (config.SeedMode == "Once")
        {
            var full = content.Events.Single(e => e.Slug == "petra-by-night");
            full.Capacity = content.Activity.Interests.Count(i => i.EventId == full.Id);
        }
        var batch = new BsonDocument
        {
            { "_id", BatchId },
            { "stories", Rows(stories) },
            { "categories", Rows(content.Categories) },
            { "sites", Rows(content.Sites) },
            { "events", Rows(content.Events) },
            { "gallery", Rows(content.Gallery) },
            { "aboutPages", Rows(content.AboutPages) },
            { "contactInfos", Rows(new[] { content.Contact }) },
            { "users", Rows(new[] { admin }) }
        };
        if (config.SeedMode == "Demo")
        {
            var coordinator = CreateDemoUser("HT_COORDINATOR_EMAIL", "coordinator@heritagetrail.local",
                "HT_COORDINATOR_PASSWORD", "LocalCoordDemo6", "HeritageTrail Coordinator", DomainContracts.CoordinatorRole);
            var member = CreateDemoUser("HT_MEMBER_EMAIL", "member@heritagetrail.local",
                "HT_MEMBER_PASSWORD", "LocalMemberDemo6", "HeritageTrail Member", DomainContracts.MemberRole, "Heritage Researcher");
            var assigned = content.Events.Single(e => e.Slug == "petra-by-night");
            assigned.CoordinatorId = coordinator.Id;
            // A past, unfinalised session lets the coordinator take attendance immediately.
            var evening = content.Events.Single(e => e.Slug == "colosseum-night-walk");
            var zone = TimeZoneInfo.FindSystemTimeZoneById(evening.TimeZone);
            var yesterday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Date.AddDays(-1);
            evening.CoordinatorId = coordinator.Id;
            evening.MeetingDate = VenueTimeZones.ToUtc(yesterday.AddHours(18).AddMinutes(45), zone);
            evening.StartDate = VenueTimeZones.ToUtc(yesterday.AddHours(19), zone);
            evening.EndDate = VenueTimeZones.ToUtc(yesterday.AddHours(20).AddMinutes(30), zone);
            evening.Itinerary = ["19:00 — Meet at the entrance", "19:15 — Walk around the amphitheatre",
                "20:30 — Return to the entrance"];
            member.CreatedAt = coordinator.CreatedAt = evening.StartDate.AddDays(-35);
            var activity = content.Activity;
            var angkor = content.Events.Single(e => e.Slug == "temple-walk-angkor");
            angkor.Capacity = 3;
            angkor.CoordinatorId = coordinator.Id;
            assigned.Capacity = 3;
            var cancelled = content.Events.Single(e => e.Slug == "giza-plateau-walk");
            cancelled.CancelledAt = DateTime.UtcNow.AddHours(-3);
            cancelled.CancelReason = "The guide is unavailable. A replacement date has not been confirmed.";

            var bookings = activity.Interests.ToList();
            var arrivals = bookings.Where(i => i.EventId == evening.Id).ToArray();
            foreach (var arrival in arrivals) arrival.CreatedAt = evening.StartDate.AddDays(-3);
            arrivals.First().CheckedInAt = evening.StartDate.AddMinutes(-10);
            bookings.Add(new EventInterest { EventId = assigned.Id, UserId = member.Id });
            bookings.Add(new EventInterest { EventId = evening.Id, UserId = member.Id, CreatedAt = evening.StartDate.AddDays(-2) });

            var past = content.Events.Single(e => e.Slug == "ming-wall-walk");
            past.CoordinatorId = coordinator.Id;
            past.FinishedAt = past.EndDate;
            bookings.Add(new EventInterest { EventId = past.Id, UserId = member.Id,
                CreatedAt = past.StartDate.AddDays(-4), CheckedInAt = past.StartDate });
            var report = new Story
            {
                Id = past.Id, EventId = past.Id, OwnerId = coordinator.Id, Author = coordinator.Name,
                Title = "A closer look at the Ming watchtowers", Submitted = true,
                Intro = "A field report from the Ming Wall walk.",
                Body = "At the first tower, the group sketched the ridge and marked the next two towers on the skyline. From the lower path, one disappeared behind a fold in the hills. The sketches showed why the builders chose the high ground."
            };
            foreach (var query in activity.Queries.Where(q => q.Subject is "Tripod at the Colosseum" or "A book about Stonehenge"))
                query.UserId = member.Id;
            batch["queries"] = Rows(activity.Queries);
            batch["contactMessages"] = Rows(activity.Messages);
            batch["stories"] = Rows(stories.Append(report));
            batch["events"] = Rows(content.Events);
            batch["users"] = Rows(activity.Members.Concat(new[] { admin, coordinator, member }));
            batch["registrations"] = Rows(bookings);
        }
        // Sample members and their conversations are opt-in for a new Compose deployment.
        if (config.SeedMode == "Once")
        {
            batch["queries"] = Rows(content.Activity.Queries);
            batch["contactMessages"] = Rows(content.Activity.Messages);
            batch["registrations"] = Rows(content.Activity.Interests);
            batch["users"] = Rows(content.Activity.Members.Prepend(admin));
        }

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

    // Creates the first administrator from configuration only on first import.
    private static User CreateAdmin()
    {
        var email = Environment.GetEnvironmentVariable("HT_ADMIN_EMAIL")?.Trim();
        if (string.IsNullOrEmpty(email)) email = "admin@heritagetrail.local";
        if (!InputRules.IsEmail(email)) throw new InvalidOperationException("Invalid HT_ADMIN_EMAIL.");

        var password = Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            throw new InvalidOperationException("HT_ADMIN_PASSWORD must be at least 12 characters.");

        var admin = new User { Name = "HeritageTrail Admin", Email = email.ToLowerInvariant(), Role = DomainContracts.AdminRole };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, password);
        return admin;
    }

    private static User CreateDemoUser(string emailVar, string defaultEmail, string passwordVar, string defaultPassword,
        string name, string role, string occupation = "Programme Coordinator")
    {
        var email = Environment.GetEnvironmentVariable(emailVar)?.Trim();
        if (string.IsNullOrEmpty(email)) email = defaultEmail;
        if (!InputRules.IsEmail(email)) throw new InvalidOperationException($"Invalid {emailVar}.");

        var password = Environment.GetEnvironmentVariable(passwordVar);
        if (string.IsNullOrWhiteSpace(password)) password = defaultPassword;
        if (password.Length < 12) throw new InvalidOperationException($"{passwordVar} must be at least 12 characters.");

        var user = new User { Name = name, Email = email.ToLowerInvariant(), Role = role, Occupation = occupation };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        return user;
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
