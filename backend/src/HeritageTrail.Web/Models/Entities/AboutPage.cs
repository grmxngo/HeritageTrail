using HeritageTrail.Web.Application.Common;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// One "About us" page. The brief names six sub-links (What we do, Our mission, Our team, Our achievements,
/// Our supporters, Read About us); the admin can edit the title, the text and the picture of each. Stored in <c>aboutPages</c>.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class AboutPage : RevisionedDocument
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Last part of the public route /about/{slug}, for example "mission".</summary>
    public string Slug { get; set; } = "";

    /// <summary>Heading of the page, exactly as the brief names it ("Our mission").</summary>
    public string Title { get; set; } = "";

    /// <summary>Page text; one paragraph per line.</summary>
    public string Content { get; set; } = "";

    /// <summary>Optional picture above the text.</summary>
    public string? HeroImage { get; set; }
}
