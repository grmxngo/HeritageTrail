using System.Text.Json.Serialization;
using MongoDB.Bson.Serialization.Attributes;

namespace HeritageTrail.Web.Models;

/// <summary>Admin forms carry the version seen by the editor. Public readers do not need it.</summary>
public abstract class RevisionedDocument
{
    // Existing documents have no field until the first successful edit increments it.
    [JsonIgnore, BsonIgnoreIfDefault]
    public long Revision { get; set; }

    // Counts what members do: registering, withdrawing, inviting. An open edit form is not out of date because of it.
    [JsonIgnore, BsonIgnoreIfDefault]
    public long Activity { get; set; }

    /// <summary>Changes with every edit and with everything members do. A deletion and an open list compare this.</summary>
    [JsonIgnore, BsonIgnore]
    public long Version => Revision + Activity;
}
