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

    /// <summary>
    /// Builds the client from the environment configuration. The connection string comes from HT_MONGO_URI
    /// when it is set (Docker, hosted databases); otherwise the local default is 127.0.0.1 plus the configured port.
    /// </summary>
    public MongoContext(EnvironmentConfig config)
    {
        DatabaseName = config.Database;
        var connectionString = Environment.GetEnvironmentVariable("HT_MONGO_URI")
            ?? $"mongodb://127.0.0.1:{config.MongoPort}";
        var settings = MongoClientSettings.FromConnectionString(connectionString);
        // Fail fast while the server is being selected or connected, so a stopped database shows as "degraded"
        // in the health endpoint rather than stalling every request for the default 30 seconds.
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
        settings.ConnectTimeout = TimeSpan.FromSeconds(2);
        _client = new MongoClient(settings);
    }

    /// <inheritdoc />
    public string DatabaseName { get; }

    /// <summary>The database handle; every collection property below is created from it.</summary>
    public IMongoDatabase Database => _client.GetDatabase(DatabaseName);

    // One collection per document type. The collection name is the lowercase camelCase form of the entity name.
    public IMongoCollection<User> Users => Database.GetCollection<User>("users");
    public IMongoCollection<Category> Categories => Database.GetCollection<Category>("categories");
    public IMongoCollection<HeritageSite> Sites => Database.GetCollection<HeritageSite>("sites");
    public IMongoCollection<Event> Events => Database.GetCollection<Event>("events");
    public IMongoCollection<EventInterest> Interests => Database.GetCollection<EventInterest>("interests");
    public IMongoCollection<GalleryItem> Gallery => Database.GetCollection<GalleryItem>("gallery");
    public IMongoCollection<AboutPage> AboutPages => Database.GetCollection<AboutPage>("aboutPages");
    public IMongoCollection<Query> Queries => Database.GetCollection<Query>("queries");
    public IMongoCollection<Invitation> Invitations => Database.GetCollection<Invitation>("invitations");
    public IMongoCollection<ContactMessage> ContactMessages => Database.GetCollection<ContactMessage>("contactMessages");
    public IMongoCollection<ContactInfo> ContactInfos => Database.GetCollection<ContactInfo>("contactInfos");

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
        // ---- Unique keys: the database itself refuses duplicates, whatever the application does -------------
        // One account per e-mail address.
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(user => user.Email),
            new CreateIndexOptions { Unique = true }));

        // One site per slug (the public route /sites/{slug} must lead to exactly one page).
        await Sites.Indexes.CreateOneAsync(new CreateIndexModel<HeritageSite>(
            Builders<HeritageSite>.IndexKeys.Ascending(site => site.Slug),
            new CreateIndexOptions { Unique = true }));

        // One programme per slug.
        await Events.Indexes.CreateOneAsync(new CreateIndexModel<Event>(
            Builders<Event>.IndexKeys.Ascending(ev => ev.Slug),
            new CreateIndexOptions { Unique = true }));

        // One interest per member and programme: this is what turns "register interest" into a toggle.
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
        await RemoveDuplicateCategoriesAsync();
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
        await Queries.Indexes.CreateOneAsync(new CreateIndexModel<Query>(
            Builders<Query>.IndexKeys.Ascending(query => query.UserId)));
    }

    /// <summary>
    /// Keeps only the oldest category for each name (case-insensitive) so the unique index can be created.
    /// Sites refer to their category by name, so nothing else has to be re-pointed.
    /// </summary>
    private async Task RemoveDuplicateCategoriesAsync()
    {
        var categories = await Categories.Find(FilterDefinition<Category>.Empty)
            .SortBy(category => category.Id)
            .ToListAsync();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicates = categories
            .Where(category => !seen.Add(category.Name.Trim()))
            .Select(category => category.Id)
            .ToList();

        if (duplicates.Count > 0)
        {
            await Categories.DeleteManyAsync(category => duplicates.Contains(category.Id));
        }
    }
}
