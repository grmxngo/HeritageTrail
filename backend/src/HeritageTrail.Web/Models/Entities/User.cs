using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;
using System.Text.Json.Serialization;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A registered account, stored in the <c>users</c> collection.
/// Everyone who registers through the public site receives the "user" role; the seed creates one "admin".
/// </summary>
[BsonIgnoreExtraElements]
public sealed class User
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Full name shown on the account page and in the admin members list.</summary>
    public string Name { get; set; } = "";

    /// <summary>Lower-cased e-mail address. A unique index guarantees that no two members share one.</summary>
    public string Email { get; set; } = "";

    /// <summary>
    /// Password hash produced by ASP.NET Core Identity's <c>PasswordHasher</c> (PBKDF2 with a random salt).
    /// The plain password is never stored and never leaves the browser.
    /// </summary>
    [JsonIgnore]
    public string PasswordHash { get; set; } = "";

    [JsonIgnore, BsonIgnoreIfNull]
    public string? SessionStamp { get; set; }

    [BsonIgnoreIfDefault]
    public long ProfileVersion { get; set; }

    [JsonIgnore, BsonIgnoreIfNull]
    public byte[]? AvatarWebP { get; set; }

    // Older accounts may have no occupation. New registrations require it.
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Occupation { get; set; }
    public string? Organization { get; set; }

    /// <summary>"user", "coordinator" or "admin". The admin controller is protected with [Authorize(Roles = "admin")].</summary>
    public string Role { get; set; } = "user";

    /// <summary>UTC moment of registration.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
