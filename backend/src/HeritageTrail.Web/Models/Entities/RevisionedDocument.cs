using System.Text.Json.Serialization;
using MongoDB.Bson.Serialization.Attributes;

namespace HeritageTrail.Web.Models;

/// <summary>Admin forms carry the version seen by the editor. Public readers do not need it.</summary>
public abstract class RevisionedDocument
{
    // Existing documents have no field until the first successful edit increments it.
    [JsonIgnore, BsonIgnoreIfDefault]
    public long Revision { get; set; }
}
