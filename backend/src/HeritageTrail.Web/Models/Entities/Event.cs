using HeritageTrail.Web.Application.Common;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;
using System.Text.Json.Serialization;

namespace HeritageTrail.Web.Models;

/// <summary>
/// A scheduled walk, cultural activity, exhibition or awareness event.
/// Stored in the <c>events</c> collection.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class Event : RevisionedDocument
{
    /// <summary>Primary key: a MongoDB ObjectId kept as a 24-character hex string.</summary>
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    /// <summary>Programme title, for example "Temple Walk — Angkor".</summary>
    public string Title { get; set; } = "";

    /// <summary>URL-friendly identifier; unique, and used by the public route /events/{slug}.</summary>
    public string Slug { get; set; } = "";

    /// <summary>One of the four codes in <see cref="EventTypes"/> (walk, cultural, exhibition, awareness).</summary>
    public string Type { get; set; } = "walk";

    /// <summary>What the programme is about.</summary>
    public string Description { get; set; } = "";

    /// <summary>Id of the <see cref="HeritageSite"/> the programme takes place at; null when not tied to a site.</summary>
    public string? SiteId { get; set; }

    /// <summary>Resolved for programme detail. Site edits remain visible without copying them into events.</summary>
    [BsonIgnore, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SiteSummary? Site { get; set; }

    /// <summary>
    /// Start of the programme as a UTC instant. The admin types the venue's local time; it is converted on save.
    /// </summary>
    public DateTime StartDate { get; set; }

    // Changes on publication, never when another member registers.
    [BsonIgnoreIfDefault]
    public long AttendanceVersion { get; set; }

    /// <summary>Mandatory earlier arrival, in UTC. The programme starts at StartDate.</summary>
    public DateTime? MeetingDate { get; set; }

    [BsonIgnore]
    public DateTime RegistrationClosesAt => MeetingDate ?? StartDate;

    /// <summary>End of the programme as a UTC instant.</summary>
    public DateTime EndDate { get; set; }

    /// <summary>IANA id of the venue's zone ("Asia/Phnom_Penh"); every page converts the UTC instants back with it.</summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>Meeting place, for example "Angkor Wat west causeway".</summary>
    public string Venue { get; set; } = "";

    /// <summary>
    /// Ordered steps of the programme, each starting with its local clock time ("06:00 — Meet at the causeway").
    /// </summary>
    public List<string> Itinerary { get; set; } = new();

    /// <summary>Optional name of the guide leading the programme.</summary>
    public string? GuideName { get; set; }

    [JsonIgnore, BsonIgnore]
    public DateTime CheckInOpensAt => RegistrationClosesAt.AddMinutes(-30);

    public bool CanCheckIn(DateTime now) => CurrentStep == 0 && now >= CheckInOpensAt && now < EndDate;
    public bool CanStart(DateTime now, long present) =>
        CurrentStep == 0 && Itinerary.Count > 0 && now >= RegistrationClosesAt && now < EndDate && present >= Minimum;

    [BsonIgnore, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProgrammeProgress? Progress { get; set; }

    public ProgrammeProgress ProgressFor(long registered, long? present = null) =>
        new(registered, Minimum, Capacity, CurrentStep, FinishedAt.HasValue, present);

    // Internal operations are separate from the public guide credit.
    [JsonIgnore, BsonIgnoreIfNull]
    public string? CoordinatorId { get; set; }
    [JsonIgnore]
    public int Minimum { get; set; } = 1;
    [JsonIgnore, BsonIgnoreIfNull]
    public int? Capacity { get; set; }
    [JsonIgnore, BsonIgnoreIfDefault]
    public int CurrentStep { get; set; }
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? FinishedAt { get; set; }

    /// <summary>Optional poster image ("/images/events/temple-walk-angkor.jpg" or an S3 URL).</summary>
    public string? PosterUrl { get; set; }
}

public sealed record ProgrammeProgress(long Registered, int Minimum, int? Capacity, int CurrentStep, bool Finished,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Present);

public sealed record SiteSummary(string Name, string Slug, string Location, List<string> Images);
