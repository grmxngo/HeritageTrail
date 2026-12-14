using HeritageTrail.Web.Infrastructure.Persistence;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Abstractions;

/// <summary>
/// The one door through which the application reaches MongoDB.
/// </summary>
/// <remarks>
/// Services and controllers depend on this interface, never on <see cref="MongoContext"/> itself, so the
/// same code runs against the real database and against the test host. Each property is a typed collection;
/// the queries themselves are written with the MongoDB driver's fluent filter builders where they are used.
/// </remarks>
public interface IHeritageTrailDb
{
    /// <summary>Name of the database in use, for example "heritagetrail_prod".</summary>
    string DatabaseName { get; }

    /// <summary>Registered members and the admin account.</summary>
    IMongoCollection<User> Users { get; }

    /// <summary>Heritage-site categories: Forts, Palaces, Museums, Temples, Monuments …</summary>
    IMongoCollection<Category> Categories { get; }

    /// <summary>Heritage sites and associated heritage locations.</summary>
    IMongoCollection<HeritageSite> Sites { get; }

    /// <summary>Programmes and events.</summary>
    IMongoCollection<Event> Events { get; }

    /// <summary>"Member wants to take part in programme" records.</summary>
    IMongoCollection<EventInterest> Interests { get; }

    /// <summary>Images added to the public gallery by the admin.</summary>
    IMongoCollection<GalleryItem> Gallery { get; }

    /// <summary>The six "About us" pages.</summary>
    IMongoCollection<AboutPage> AboutPages { get; }

    /// <summary>Queries raised by members and the admin's replies.</summary>
    IMongoCollection<Query> Queries { get; }

    /// <summary>"Invite a friend" mails sent by members.</summary>
    IMongoCollection<Invitation> Invitations { get; }

    /// <summary>Messages sent through the "Contact Us" form.</summary>
    IMongoCollection<ContactMessage> ContactMessages { get; }

    /// <summary>The organisation's office details (one document).</summary>
    IMongoCollection<ContactInfo> ContactInfos { get; }

    /// <summary>True when the database answers a ping command; used by the /healthz endpoint.</summary>
    bool Ping();
}
