using HeritageTrail.Web.Application.Common;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A heritage site or an associated heritage location, stored in the <c>sites</c> collection.
/// The public site detail page shows the fields in this order: name, location, history, architecture and
/// significance, cultural background, images, timeline, video, facts, programmes.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class HeritageSite : RevisionedDocument
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>"Heritage Site Link → Site Name".</summary>
    public string Name { get; set; } = "";

    /// <summary>URL-friendly identifier such as "angkor-wat"; unique, and used by the public route /sites/{slug}.</summary>
    public string Slug { get; set; } = "";

    /// <summary>Name of a <see cref="Category"/>, for example "Temples".</summary>
    public string Category { get; set; } = "";

    // The display name remains available for filtering and older readers.
    [System.Text.Json.Serialization.JsonIgnore, BsonIgnoreIfNull]
    public string? CategoryId { get; set; }

    /// <summary>"Heritage Site Link → Location", for example "Siem Reap, Cambodia".</summary>
    public string Location { get; set; } = "";

    public string? CountryCode { get; set; }
    public string? Region { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? SearchText { get; set; }

    /// <summary>"Heritage Site Link → Historical Background".</summary>
    public string HistoricalBackground { get; set; } = "";

    /// <summary>"Heritage Site Link → Architecture and Significance".</summary>
    public string ArchitectureSignificance { get; set; } = "";

    /// <summary>Cultural background of the place; optional.</summary>
    public string? CulturalBackground { get; set; }

    /// <summary>A legend or folklore text shown in a collapsible "The story" block; optional.</summary>
    public string? Story { get; set; }

    /// <summary>Site-relative paths such as "/images/sites/petra/img0.jpg", in display order. The first is the default cover.</summary>
    public List<string> Images { get; set; } = new();
    public List<PhotoNote> PhotoNotes { get; set; } = [];

    /// <summary>The selected photograph must belong to Images.</summary>
    public string? CoverImage { get; set; }

    /// <summary>Short facts listed on the site page ("What to know").</summary>
    public List<string> Facts { get; set; } = new();

    /// <summary>Optional film about the site.</summary>
    public string? Video { get; set; }

    /// <summary>Optional illustrated explainer film ("/videos/explainers/angkor-wat.webm").</summary>
    public string? ExplainerVideo { get; set; }

    /// <summary>
    /// True for the "Other Heritage Locations" of the brief: historical or cultural locations associated with the
    /// organisation. They are listed separately from the main heritage sites.
    /// </summary>
    public bool IsAssociated { get; set; }

    /// <summary>Position among the "Featured places" of the homepage, from 1; null when staff did not choose the site.</summary>
    public int? HomePlace { get; set; }

    /// <summary>Dated milestones shown as "A living history".</summary>
    public List<TimelinePoint> Timeline { get; set; } = new();

    /// <summary>Optional quotation displayed beside the history.</summary>
    public Epigraph? Quote { get; set; }

    /// <summary>Optional name of the guide associated with the site.</summary>
    public string? GuideName { get; set; }

    /// <summary>Latitude and longitude used for the "View on map" link; null when unknown.</summary>
    public double? Lat { get; set; }
    public double? Lon { get; set; }

    /// <summary>UTC moment the document was created.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One row of a site timeline, for example Year = "1238", Text = "Ibn al-Ahmar founds the Nasrid emirate".</summary>
public sealed class TimelinePoint
{
    public string Year { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>A quotation and the person or work it is attributed to.</summary>
public sealed class Epigraph
{
    public string Text { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed record PhotoNote(string Url, string Description, string Credit, string Source, int FocusX, int FocusY);
