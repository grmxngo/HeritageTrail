using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// One image in the public gallery, added by the admin. Stored in the <c>gallery</c> collection.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class GalleryItem
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Image path: a media-library path ("/images/sites/petra/img2.jpg") or an S3 URL.</summary>
    public string ImageUrl { get; set; } = "";

    /// <summary>Caption shown under the photograph.</summary>
    public string Caption { get; set; } = "";

    /// <summary>What the image shows: "site" for a heritage site, "event" for a programme.</summary>
    public string RefType { get; set; } = "site";

    /// <summary>Optional id of the related site or event document.</summary>
    public string? RefId { get; set; }

    /// <summary>Only photos published from a coordinator's submission have a known itinerary stop.</summary>
    [BsonIgnoreIfNull, System.Text.Json.Serialization.JsonIgnore]
    public int? Step { get; set; }
}
