using HeritageTrail.Web.Application.Common;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A question raised by a member ("Raise query") and answered by the admin ("Replying queries").
/// Stored in the <c>queries</c> collection.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class MemberQuery : RevisionedDocument
{
    // Older documents have no operation key. A sparse unique index excludes them.
    [BsonIgnoreIfNull, System.Text.Json.Serialization.JsonIgnore]
    public string? OperationId { get; set; }

    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Id of the <see cref="User"/> who asked.</summary>
    public string UserId { get; set; } = "";

    public string Subject { get; set; } = "";
    public string Message { get; set; } = "";

    /// <summary>"Open" until the admin replies, then "Answered".</summary>
    public string Status { get; set; } = DomainContracts.QueryOpen;

    /// <summary>The admin's answer; null while the query is open.</summary>
    public string? Reply { get; set; }

    /// <summary>UTC moment of the reply.</summary>
    public DateTime? RepliedAt { get; set; }

    /// <summary>UTC moment the query was raised.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
