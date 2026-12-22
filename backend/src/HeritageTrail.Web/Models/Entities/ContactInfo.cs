using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// The organisation's contact details shown on the "Contact Us" page and edited by the admin.
/// The <c>contactInfos</c> collection holds a single document.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class ContactInfo : RevisionedDocument
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";

    /// <summary>Short note such as the office hours.</summary>
    public string Note { get; set; } = "";
}
