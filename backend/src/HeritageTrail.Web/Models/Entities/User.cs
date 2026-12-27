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

    [JsonIgnore, BsonIgnoreIfNull]
    public string? EmailChangeHash { get; set; }
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? EmailChangeAt { get; set; }
    [JsonIgnore, BsonIgnoreIfDefault]
    public int EmailChangeFailures { get; set; }

    [BsonIgnoreIfNull]
    public DateTime? EmailVerifiedAt { get; set; }
    [JsonIgnore, BsonIgnoreIfNull]
    public string? VerificationHash { get; set; }
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? VerificationSentAt { get; set; }
    [JsonIgnore, BsonIgnoreIfDefault]
    public int VerificationFailures { get; set; }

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

    /// <summary>
    /// SHA-256 of the code in the latest "forgot password" link, or null when no link is open. Only the hash is
    /// stored, so somebody who can read the database still cannot open the link.
    /// </summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public string? ResetTokenHash { get; set; }

    /// <summary>Pending request. No usable reset code exists until the worker claims it.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? ResetRequestedAt { get; set; }

    /// <summary>UTC moment at which the latest link was sent.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? ResetSentAt { get; set; }

    /// <summary>UTC moment at which staff locked the account, or null while it is open.</summary>
    public DateTime? LockedAt { get; set; }

    /// <summary>Why the account was locked. The member reads this when trying to log in.</summary>
    public string? LockReason { get; set; }
    [JsonIgnore, BsonIgnoreIfNull]
    public string? SessionStamp { get; set; }

    /// <summary>When the member last had their account page in front of them. Anything later is new to them.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? AccountSeenAt { get; set; }

    /// <summary>When an admin gave or removed the coordinator role. The next page of that person says so.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? RoleChangedAt { get; set; }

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
