using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Abstractions;

/// <summary>
/// The one door through which the application reaches MongoDB.
/// </summary>
/// <remarks>The host supplies the database. Queries use the MongoDB driver on typed collections.</remarks>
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

    /// <summary>Editorial field stories and programme recaps.</summary>
    IMongoCollection<Story> Stories { get; }

    /// <summary>Programmes and events.</summary>
    IMongoCollection<Event> Events { get; }

    /// <summary>"Member wants to take part in programme" records.</summary>
    IMongoCollection<EventInterest> Interests { get; }

    /// <summary>Images added to the public gallery by the admin.</summary>
    IMongoCollection<GalleryItem> Gallery { get; }

    /// <summary>The six "About us" pages.</summary>
    IMongoCollection<AboutPage> AboutPages { get; }

    /// <summary>Queries raised by members and the admin's replies.</summary>
    IMongoCollection<MemberQuery> Queries { get; }

    /// <summary>"Invite a friend" mails sent by members.</summary>
    IMongoCollection<Invitation> Invitations { get; }

    /// <summary>Messages sent through the "Contact Us" form.</summary>
    IMongoCollection<ContactMessage> ContactMessages { get; }

    /// <summary>The organisation's office details (one document).</summary>
    IMongoCollection<ContactInfo> ContactInfos { get; }

    Task<bool> AddressRetiredAsync(IClientSessionHandle session, string address);
    /// <summary>The address made from a name, or the next free one ("petra-2") when a deleted record had it.</summary>
    Task<string> FreeAddressAsync(string folder, string slug);
    Task RetireAddressAsync(IClientSessionHandle session, string address);

    IMongoCollection<AssetDeletion> AssetDeletions { get; }

    Task<T> SnapshotAsync<T>(Func<IClientSessionHandle, Task<T>> read);

    // MongoDB may retry the callback. It must contain only database operations using that session.
    Task<T> CatalogueWriteAsync<T>(Func<IClientSessionHandle, Task<T>> write);

    /// <summary>True when the database answers a ping command; used by the /healthz endpoint.</summary>
    bool Ping();
}
