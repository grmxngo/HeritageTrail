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

    [JsonIgnore] public int Capacity { get; set; } = 20;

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

    /// <summary>Set by the coordinator or an admin. It closes attendance until an admin reopens the programme.</summary>
    [BsonIgnore]
    public bool Finished => FinishedAt.HasValue;

    /// <summary>Members who registered and withdrew again, so that nobody waits for them at the meeting point.</summary>
    [BsonIgnoreIfNull, JsonIgnore]
    public List<Withdrawal>? Withdrawals { get; set; }

    /// <summary>What an admin last changed about the day or the place, for the members who had registered before.</summary>
    [BsonIgnoreIfNull, JsonIgnore]
    public ScheduleChange? Change { get; set; }

    /// <summary>Every such change, so that a later one does not hide an earlier one from somebody who has not read it.</summary>
    [BsonIgnoreIfNull, JsonIgnore]
    public List<ScheduleChange>? Changes { get; set; }

    [BsonIgnore, JsonIgnore]
    public List<ScheduleChange> AllChanges => Changes ?? (Change is null ? [] : [Change]);

    /// <summary>What the day and the place were at that moment, where they differ from now. Null when nothing changed.</summary>
    public string? ChangesSince(DateTime moment)
    {
        var later = AllChanges.Where(c => c.At > moment).ToList();
        // The oldest one names what the reader knew. If the programme went back to that, name what came between.
        string? First(string start, string now) => later.Where(c => c.Text.StartsWith(start, StringComparison.Ordinal))
            .OrderBy(c => c.At).FirstOrDefault(c => c.Text != now)?.Text;
        var parts = new[] { First(ScheduleChange.Time, ScheduleChange.OldTime(this)), First(ScheduleChange.Place, ScheduleChange.OldPlace(this)) };
        return parts.All(p => p is null) ? null : string.Join(' ', parts.Where(p => p is not null));
    }

    /// <summary>Set once by an admin. The programme stays visible, so the people who registered can read why.</summary>
    [BsonIgnoreIfNull, JsonIgnore]
    public DateTime? CancelledAt { get; set; }

    /// <summary>Why it was cancelled, in the words that members read.</summary>
    [BsonIgnoreIfNull, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancelReason { get; set; }

    [BsonIgnore]
    public bool Cancelled => CancelledAt.HasValue;

    /// <summary>Over: finished or cancelled by a person, or past its published end.</summary>
    public bool HasEnded(DateTime now) => Finished || Cancelled || EndDate < now;
    /// <summary>The published end has passed, but nobody has closed the attendance.</summary>
    public bool WaitsForFinish(DateTime now) => !Finished && !Cancelled && EndDate < now;
    public bool CanCancel(DateTime now) => !HasEnded(now);

    // Late arrivals can be checked in until someone finishes the programme.
    public bool CanCheckIn(DateTime now) => !Finished && !Cancelled && now >= CheckInOpensAt;
    public bool CanFinish(DateTime now) => !Finished && !Cancelled && now >= StartDate;

    // Internal operations are separate from the public guide credit.
    [JsonIgnore, BsonIgnoreIfNull]
    public string? CoordinatorId { get; set; }
    /// <summary>Who led it before, so that this person reads on their page who took over.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public string? PreviousCoordinatorId { get; set; }
    /// <summary>When the coordinator last looked at the programme. Null: not since it was given to them.</summary>
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? CoordinatorSeenAt { get; set; }
    /// <summary>The coordinator has not yet seen the programme, or its latest change of time or place.</summary>
    [JsonIgnore, BsonIgnore]
    public bool CoordinatorUnaware => CoordinatorId is not null && (CoordinatorSeenAt is null || Change?.At > CoordinatorSeenAt);
    [JsonIgnore, BsonIgnoreIfNull]
    public DateTime? FinishedAt { get; set; }

    /// <summary>Optional poster image ("/images/events/temple-walk-angkor.jpg" or an S3 URL).</summary>
    public string? PosterUrl { get; set; }
}

public sealed record Withdrawal(string UserId, DateTime At);

public sealed record ScheduleChange(DateTime At, string Text)
{
    public const string Time = "The time changed.", Place = "The meeting point changed.";

    public static string OldTime(Event ev) => $"{Time} It was " + VenueTimeZones.Local(ev.RegistrationClosesAt, ev.TimeZone)
        .ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ".";
    public static string OldPlace(Event ev) => $"{Place} It was {ev.Venue}.";
}

public sealed record SiteSummary(string Name, string Slug, string Location, List<string> Images);
