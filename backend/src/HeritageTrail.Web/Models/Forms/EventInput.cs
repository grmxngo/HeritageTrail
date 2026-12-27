using System.ComponentModel.DataAnnotations;
using System.Globalization;
using HeritageTrail.Web.Application.Common;

namespace HeritageTrail.Web.Models.Forms;

/// <summary>
/// Everything the admin "Programme" form posts. The two date fields are kept as text on purpose: the admin
/// types the venue's local clock time, an unparseable value must be shown back instead of silently turning
/// into a default date, and the conversion to UTC is handled by AdminEventsService.
/// </summary>
public sealed class EventInput
{
    /// <summary>Format produced by the browser's datetime-local control and accepted by this form.</summary>
    public const string LocalFormat = "yyyy-MM-ddTHH:mm";

    /// <summary>Id of the programme being edited; empty when the form creates a new programme.</summary>
    public string? Id { get; set; }

    // Missing on creation. An edit must prove which version the user actually saw.
    public long? Revision { get; set; }

    [Required(ErrorMessage = "Title is required.")]
    [StringLength(160, ErrorMessage = "Title must be 160 characters or fewer.")]
    [Display(Name = "Title")]
    public string Title { get; set; } = "";

    /// <summary>Optional URL identifier; generated from the title when left empty.</summary>
    [StringLength(160)]
    [Display(Name = "Web address (optional)")]
    public string? Slug { get; set; }

    [Required(ErrorMessage = "Choose one of the four programme types.")]
    [Display(Name = "Type")]
    public string Type { get; set; } = "";

    [Range(1, int.MaxValue)]
    public int Capacity { get; set; } = 20;

    /// <summary>Id of the site the programme takes place at; empty for "— none —".</summary>
    [Display(Name = "Site")]
    public string? SiteId { get; set; }

    /// <summary>Start in the venue's local time, formatted as <see cref="LocalFormat"/>.</summary>
    [Required(ErrorMessage = "Enter the start date and time.")]
    [Display(Name = "Start")]
    public string StartDate { get; set; } = "";

    /// <summary>End in the venue's local time, formatted as <see cref="LocalFormat"/>.</summary>
    [Required(ErrorMessage = "Enter the end date and time.")]
    [Display(Name = "End")]
    public string EndDate { get; set; } = "";

    [Required(ErrorMessage = "Choose the time zone of the venue.")]
    [Display(Name = "Time zone")]
    public string TimeZone { get; set; } = "";

    [Display(Name = "Required arrival (optional, local time on the start date)")]
    public string? MeetingTime { get; set; }

    [Display(Name = "Venue or meeting point")]
    public string? Venue { get; set; }
    [Display(Name = "Description")]
    public string? Description { get; set; }

    /// <summary>Programme steps, one per line, each starting with its local clock time ("06:00 — Meet at …").</summary>
    [Display(Name = "Itinerary")]
    public string? ItineraryText { get; set; }

    /// <summary>Optional name of the guide leading the programme.</summary>
    [Display(Name = "Guide")]
    public string? GuideName { get; set; }

    /// <summary>Poster already stored for the programme (a library path or an upload path).</summary>
    public string? PosterUrl { get; set; }

    /// <summary>New poster chosen in the upload control; replaces the stored one when accepted.</summary>
    [Display(Name = "Upload a new poster")]
    public IFormFile? Poster { get; set; }

    /// <summary>True when the admin ticked "remove the current poster".</summary>
    public bool RemovePoster { get; set; }

    /// <summary>
    /// Reads a local date and time typed by the admin. Returns false for anything that is not exactly the
    /// datetime-local format, so "not-a-date" is rejected instead of becoming 01/01/0001.
    /// </summary>
    public static bool TryParseLocal(string? text, out DateTime local) =>
        DateTime.TryParseExact((text ?? "").Trim(), new[] { LocalFormat, "yyyy-MM-ddTHHmm" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out local);

    /// <summary>Writes a UTC instant as the venue's local time in the form's format.</summary>
    public static string FormatLocal(DateTime utc, string? timeZone) =>
        utc == default ? "" : VenueTimeZones.Local(utc, timeZone).ToString(LocalFormat, CultureInfo.InvariantCulture);

    /// <summary>Splits the itinerary textarea into its non-empty, trimmed lines.</summary>
    public static List<string> ParseItinerary(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>
    /// Fills a form from a stored programme: UTC instants are written back as the venue's local clock time,
    /// so saving the form again without changes does not shift them.
    /// </summary>
    public static EventInput FromEvent(Event ev) => new()
    {
        Id = ev.Id,
        Revision = ev.Revision,
        Title = ev.Title,
        Slug = ev.Slug,
        Type = ev.Type,
        SiteId = ev.SiteId,
        MeetingTime = ev.MeetingDate is { } meeting ? VenueTimeZones.Local(meeting, ev.TimeZone).ToString("HH:mm", CultureInfo.InvariantCulture) : null,
        Capacity = ev.Capacity,
        StartDate = FormatLocal(ev.StartDate, ev.TimeZone),
        EndDate = FormatLocal(ev.EndDate, ev.TimeZone),
        TimeZone = ev.TimeZone,
        Venue = ev.Venue,
        Description = ev.Description,
        ItineraryText = string.Join("\n", ev.Itinerary),
        GuideName = ev.GuideName,
        PosterUrl = ev.PosterUrl
    };
}
