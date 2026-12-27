using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A message a visitor sent through the "Contact Us" form, stored in <c>contactMessages</c> and read by the admin.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class ContactMessage
{
    // Older documents have no operation key. A sparse unique index excludes them.
    [BsonIgnoreIfNull, System.Text.Json.Serialization.JsonIgnore]
    public string? OperationId { get; set; }

    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Message { get; set; } = "";

    /// <summary>UTC moment the message was sent.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [BsonIgnoreIfNull]
    public string? Reply { get; set; }
    [BsonIgnoreIfNull]
    public string? ReplyState { get; set; }
    [BsonIgnoreIfNull]
    public string? ReplyClaim { get; set; }
    public long ReplyRevision { get; set; }
    [BsonIgnoreIfNull]
    public DateTime? ReplyStartedAt { get; set; }

    /// <summary>Set when an admin has dealt with the message, cleared when they take that back.</summary>
    [BsonIgnoreIfNull]
    public DateTime? HandledAt { get; set; }
}
