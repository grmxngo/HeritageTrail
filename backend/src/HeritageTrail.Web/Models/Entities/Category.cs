using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// One heritage-site category (Forts, Palaces, Museums, Temples, Monuments …) in the <c>categories</c> collection.
/// A site stores both the id and the name of its category, so a rename also updates the sites that use it.
/// Deletion is blocked while sites still use the category.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class Category
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Display name; a unique index prevents the same name from being stored twice.</summary>
    public string Name { get; set; } = "";

    /// <summary>Earlier names. Old addresses and searches with them still find the sites.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<string> FormerNames { get; set; } = [];
}
