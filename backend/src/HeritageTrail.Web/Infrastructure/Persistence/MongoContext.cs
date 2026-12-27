using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Infrastructure.Persistence;

/// <summary>
/// Connects to MongoDB and exposes one typed collection per document type.
/// </summary>
/// <remarks>
/// The connection is created once (the class is registered as a singleton). Creating a <see cref="MongoClient"/>
/// does not open a network connection; the driver connects lazily on the first query. The short timeouts make
/// sure that a missing database is reported within two seconds instead of hanging a request.
/// </remarks>
public sealed class MongoContext : IHeritageTrailDb
{
    private readonly MongoClient _client;

    /// <summary>Prepares the client. No connection is opened until the first query.</summary>
    public MongoContext(EnvironmentConfig config)
    {
        DatabaseName = config.Database;
        var connectionString = Environment.GetEnvironmentVariable("HT_MONGO_URI")
            ?? throw new InvalidOperationException("Missing HT_MONGO_URI.");
        var settings = MongoClientSettings.FromConnectionString(connectionString);
        // Fail fast while the server is being selected or connected, so a stopped database shows as "degraded"
        // in the health endpoint rather than stalling every request for the default 30 seconds.
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
        settings.ConnectTimeout = TimeSpan.FromSeconds(2);
        _client = new MongoClient(settings);
    }

    /// <summary>
    /// Waits until the database accepts writes. When Docker Desktop starts, it starts all containers together and
    /// the database needs longer than the API. Gives up after the limit with the last error.
    /// </summary>
    public async Task WaitUntilWritableAsync(TimeSpan limit, ILogger logger)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var hello = await Database.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1));
                if (hello.GetValue("isWritablePrimary", false).ToBoolean()) return;
                if (waited.Elapsed > limit) throw new TimeoutException("MongoDB is running but does not accept writes.");
            }
            catch (Exception ex) when (ex is MongoException or TimeoutException && waited.Elapsed <= limit)
            {
                logger.LogInformation("Waiting for MongoDB ({Seconds:0} s): {Problem}", waited.Elapsed.TotalSeconds, ex.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    /// <inheritdoc />
    public string DatabaseName { get; }

    /// <summary>The database handle; every collection property below is created from it.</summary>
    public IMongoDatabase Database => _client.GetDatabase(DatabaseName);

    // One collection per document type. The collection name is the lowercase camelCase form of the entity name.
    public IMongoCollection<User> Users => Database.GetCollection<User>("users");
    public IMongoCollection<Category> Categories => Database.GetCollection<Category>("categories");
    public IMongoCollection<HeritageSite> Sites => Database.GetCollection<HeritageSite>("sites");
    public IMongoCollection<Story> Stories => Database.GetCollection<Story>("stories");
    public IMongoCollection<Event> Events => Database.GetCollection<Event>("events");
    public IMongoCollection<EventInterest> Interests => Database.GetCollection<EventInterest>("registrations");
    public IMongoCollection<GalleryItem> Gallery => Database.GetCollection<GalleryItem>("gallery");
    public IMongoCollection<AboutPage> AboutPages => Database.GetCollection<AboutPage>("aboutPages");
    public IMongoCollection<MemberQuery> Queries => Database.GetCollection<MemberQuery>("queries");
    public IMongoCollection<Invitation> Invitations => Database.GetCollection<Invitation>("invitations");
    public IMongoCollection<ContactMessage> ContactMessages => Database.GetCollection<ContactMessage>("contactMessages");
    public IMongoCollection<ContactInfo> ContactInfos => Database.GetCollection<ContactInfo>("contactInfos");

    public IMongoCollection<AssetDeletion> AssetDeletions => Database.GetCollection<AssetDeletion>("assetDeletions");
    private IMongoCollection<BsonDocument> Writes => Database.GetCollection<BsonDocument>("catalogueWrites");

    private IMongoCollection<BsonDocument> Retired => Database.GetCollection<BsonDocument>("retiredAddresses");

    /// <summary>True when a deleted record once used this address, so an old link never opens a different page.</summary>
    public Task<bool> AddressRetiredAsync(IClientSessionHandle session, string address) =>
        Retired.Find(session, new BsonDocument("_id", address)).AnyAsync();

    /// <inheritdoc />
    public async Task<string> FreeAddressAsync(string folder, string slug)
    {
        // The address was not typed by the editor, so a retired one is not their problem to solve.
        var records = Database.GetCollection<BsonDocument>(folder);
        var free = slug;
        for (var number = 2; await Retired.Find(new BsonDocument("_id", $"/{folder}/{free}")).AnyAsync() ||
             (free != slug && await records.Find(new BsonDocument("Slug", free)).AnyAsync()); number++)
            free = $"{slug}-{number}";
        return free;
    }

    public Task RetireAddressAsync(IClientSessionHandle session, string address) =>
        Retired.InsertOneAsync(session, new BsonDocument("_id", address));

    // The review screen must see a single version of both parent and dependent rows.
    public async Task<T> SnapshotAsync<T>(Func<IClientSessionHandle, Task<T>> read)
    {
        using var session = await _client.StartSessionAsync(new ClientSessionOptions { Snapshot = true });
        return await read(session);
    }

    /// <summary>Runs a change of the catalogue as one transaction, one at a time.</summary>
    public async Task<T> CatalogueWriteAsync<T>(Func<IClientSessionHandle, Task<T>> write)
    {
        using var session = await _client.StartSessionAsync();
        return await session.WithTransactionAsync(async (s, token) =>
        {
            // Reading a parent and inserting a child alone allows write skew under snapshot isolation.
            // This small catalogue deliberately serializes related writes across API instances.
            var gate = await Writes.UpdateOneAsync(s, new BsonDocument("_id", "catalogue"),
                new BsonDocument("$inc", new BsonDocument("sequence", 1L)), cancellationToken: token);
            if (gate.MatchedCount != 1) throw new InvalidOperationException("Catalogue not initialized.");
            return await write(s);
        }, new TransactionOptions(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority.With(journal: true)));
    }

    /// <inheritdoc />
    public bool Ping()
    {
        try
        {
            // The "ping" command is the lightest possible round trip: it only proves the server is reachable.
            Database.RunCommand<BsonDocument>(new BsonDocument("ping", 1));
            return true;
        }
        catch (Exception)
        {
            // Any driver error (server stopped, network down) simply means "not available"; the caller decides
            // what to do with that, so the reason is not needed here.
            return false;
        }
    }

    /// <summary>
    /// Creates the indexes the application relies on. Safe to call on every start-up: MongoDB ignores an index
    /// that already exists with the same keys and options.
    /// </summary>
    public async Task EnsureIndexesAsync()
    {
        var hello = await Database.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1));
        if (!hello.Contains("setName"))
            throw new InvalidOperationException("HeritageTrail requires a MongoDB replica set for transactional writes.");
        await Writes.UpdateOneAsync(new BsonDocument("_id", "catalogue"),
            new BsonDocument("$setOnInsert", new BsonDocument("sequence", 0L)), new UpdateOptions { IsUpsert = true });
        await AssetDeletions.Indexes.CreateOneAsync(new CreateIndexModel<AssetDeletion>(
            Builders<AssetDeletion>.IndexKeys.Ascending(x => x.DueAt)));
        var once = new CreateIndexOptions { Unique = true, Sparse = true };
        await Queries.Indexes.CreateOneAsync(new CreateIndexModel<MemberQuery>(
            Builders<MemberQuery>.IndexKeys.Ascending(x => x.OperationId), once));
        await ContactMessages.Indexes.CreateOneAsync(new CreateIndexModel<ContactMessage>(
            Builders<ContactMessage>.IndexKeys.Ascending(x => x.OperationId), once));
        await Invitations.Indexes.CreateOneAsync(new CreateIndexModel<Invitation>(
            Builders<Invitation>.IndexKeys.Ascending(x => x.OperationId), once));

        // ---- Unique keys: the database itself refuses duplicates, whatever the application does -------------
        // One account per e-mail address.
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(user => user.Email),
            new CreateIndexOptions { Unique = true }));

        // Looks up the account behind a "forgot password" link.
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(user => user.ResetTokenHash), new CreateIndexOptions { Sparse = true }));
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(user => user.ResetRequestedAt), new CreateIndexOptions { Sparse = true }));

        // One site per slug (the public route /sites/{slug} must lead to exactly one page).
        await Sites.Indexes.CreateOneAsync(new CreateIndexModel<HeritageSite>(
            Builders<HeritageSite>.IndexKeys.Ascending(site => site.Slug),
            new CreateIndexOptions { Unique = true }));

        // One programme per slug.
        await Events.Indexes.CreateOneAsync(new CreateIndexModel<Event>(
            Builders<Event>.IndexKeys.Ascending(ev => ev.Slug),
            new CreateIndexOptions { Unique = true }));

        // Enforce one row per member and programme even if two tabs register together.
        await Interests.Indexes.CreateOneAsync(new CreateIndexModel<EventInterest>(
            Builders<EventInterest>.IndexKeys.Ascending(interest => interest.EventId).Ascending(interest => interest.UserId),
            new CreateIndexOptions { Unique = true }));

        // One About us page per slug.
        await AboutPages.Indexes.CreateOneAsync(new CreateIndexModel<AboutPage>(
            Builders<AboutPage>.IndexKeys.Ascending(page => page.Slug),
            new CreateIndexOptions { Unique = true }));

        // One category per name, compared case-insensitively, so "temples" cannot sit next to "Temples".
        // A database created before this rule existed may already hold duplicates; they are merged first,
        // otherwise creating the unique index would fail.
        await RepairCategoryLinksAsync();
        await Categories.Indexes.CreateOneAsync(new CreateIndexModel<Category>(
            Builders<Category>.IndexKeys.Ascending(category => category.Name),
            new CreateIndexOptions
            {
                Unique = true,
                Collation = new Collation("en", strength: CollationStrength.Secondary)
            }));

        // ---- Look-up indexes for the lists the pages request most often ------------------------------------
        // Heritage Sites page: filter by category and by "associated location" flag.
        await Sites.Indexes.CreateOneAsync(new CreateIndexModel<HeritageSite>(
            Builders<HeritageSite>.IndexKeys.Ascending(site => site.Category).Ascending(site => site.IsAssociated)));

        // Programme lists: by start date, and "programmes at this site" by site.
        await Events.Indexes.CreateOneAsync(new CreateIndexModel<Event>(
            Builders<Event>.IndexKeys.Ascending(ev => ev.SiteId).Ascending(ev => ev.StartDate)));

        // Account page: a member's interests and queries.
        await Interests.Indexes.CreateOneAsync(new CreateIndexModel<EventInterest>(
            Builders<EventInterest>.IndexKeys.Ascending(interest => interest.UserId)));
        await Queries.Indexes.CreateOneAsync(new CreateIndexModel<MemberQuery>(
            Builders<MemberQuery>.IndexKeys.Ascending(query => query.UserId)));
    }

    // Resolve every named site before removing redundant categories. One atomic migration
    // also repairs legacy references whose spelling no longer exists after an earlier boot.
    private async Task RepairCategoryLinksAsync()
    {
        using var session = await _client.StartSessionAsync();
        await session.WithTransactionAsync(async (tx, token) =>
        {
            var categories = await Categories.Find(tx, FilterDefinition<Category>.Empty)
                .SortBy(c => c.Id).ToListAsync(token);
            var groups = categories.GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToArray();
            var names = groups.ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            if (names.ContainsKey("")) throw new InvalidOperationException("Blank category. Review the catalogue before upgrading.");
            var sites = await Sites.Find(tx, FilterDefinition<HeritageSite>.Empty)
                .Project(s => new { s.Id, s.Category, s.CategoryId }).ToListAsync(token);
            foreach (var site in sites)
            {
                if (string.IsNullOrWhiteSpace(site.Category) && site.CategoryId is null && categories.Count == 0) continue;
                if (!names.TryGetValue(site.Category?.Trim() ?? "", out var parent) ||
                    (site.CategoryId != null && !categories.Any(c => c.Id == site.CategoryId &&
                        string.Equals(c.Name.Trim(), parent.Name.Trim(), StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidOperationException($"Unresolved category for site {site.Id}. Review before upgrading.");
                var name = parent.Name.Trim();
                if (site.Category == name && site.CategoryId == parent.Id) continue;
                var update = Builders<HeritageSite>.Update.Set(s => s.Category, name).Set(s => s.CategoryId, parent.Id);
                if (site.Category != name) update = update.Inc(s => s.Revision, 1);
                await Sites.UpdateOneAsync(tx, s => s.Id == site.Id, update, cancellationToken: token);
            }
            var redundant = groups.SelectMany(g => g.Skip(1)).Select(c => c.Id).ToList();
            if (redundant.Count > 0)
                await Categories.DeleteManyAsync(tx, c => redundant.Contains(c.Id), cancellationToken: token);
            foreach (var parent in names.Values.Where(c => c.Name != c.Name.Trim()))
                await Categories.UpdateOneAsync(tx, c => c.Id == parent.Id,
                    Builders<Category>.Update.Set(c => c.Name, parent.Name.Trim()), cancellationToken: token);
            return true;
        }, new TransactionOptions(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority.With(journal: true)));
    }
}
