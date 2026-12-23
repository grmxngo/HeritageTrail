using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// "Member X wants to take part in programme Y", stored in the <c>interests</c> collection.
/// A unique index on (EventId, UserId) prevents duplicate registrations.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class EventInterest
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Id of the <see cref="Event"/> the member is interested in.</summary>
    public string EventId { get; set; } = "";

    /// <summary>Id of the <see cref="User"/> who expressed interest.</summary>
    public string UserId { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore, BsonIgnoreIfNull]
    public DateTime? CheckedInAt { get; set; }

    /// <summary>UTC moment the interest was recorded.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
