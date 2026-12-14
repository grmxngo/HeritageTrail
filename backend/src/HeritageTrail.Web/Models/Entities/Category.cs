using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// One heritage-site category (Forts, Palaces, Museums, Temples, Monuments …) in the <c>categories</c> collection.
/// A site refers to its category by name, so renaming a category here would orphan its sites; the admin can only
/// add and delete categories, and deletion is blocked while sites still use it.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class Category
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Display name; a unique index prevents the same name from being stored twice.</summary>
    public string Name { get; set; } = "";
}
