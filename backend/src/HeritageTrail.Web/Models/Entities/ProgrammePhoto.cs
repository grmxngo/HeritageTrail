using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace HeritageTrail.Web.Models;

// Pending photos stay private until the admin approves publication.
public sealed class ProgrammePhoto
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; init; } = ObjectId.GenerateNewId().ToString();
    public required string EventId { get; init; }
    public required string SubmittedBy { get; init; }
    public required int Step { get; init; }
    public required string Caption { get; init; }
    public required byte[] WebP { get; init; }
}
