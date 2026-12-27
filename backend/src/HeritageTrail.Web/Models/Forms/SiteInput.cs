using System.ComponentModel.DataAnnotations;
using System.Globalization;
using HeritageTrail.Web.Application.Common;

namespace HeritageTrail.Web.Models.Forms;

/// <summary>
/// Everything the admin "Site" form posts. ASP.NET Core MVC binds every property from the form field of the
/// same name (name, slug, category …), the data annotations validate it, and the site service maps it to a
/// <see cref="HeritageSite"/>. Keeping the form shape separate from the entity means the entity never has to
/// carry strings such as "year | text" that only exist on the way in.
/// </summary>
public sealed class SiteInput
{
    /// <summary>Id of the site being edited; empty when the form creates a new site.</summary>
    public string? Id { get; set; }

    // Missing on creation. An edit must prove which version the user actually saw.
    public long? Revision { get; set; }

    [Required(ErrorMessage = "Name is required.")]
    [StringLength(120, ErrorMessage = "Name must be 120 characters or fewer.")]
    [Display(Name = "Name")]
    public string Name { get; set; } = "";

    /// <summary>Optional URL identifier such as "angkor-wat"; generated from the name when left empty.</summary>
    [StringLength(120)]
    [Display(Name = "Web address (optional)")]
    public string? Slug { get; set; }

    [Required(ErrorMessage = "Choose a category.")]
    [Display(Name = "Category")]
    public string Category { get; set; } = "";

    [Required(ErrorMessage = "Location is required.")]
    [StringLength(120, ErrorMessage = "Location must be 120 characters or fewer.")]
    [Display(Name = "Location")]
    public string Location { get; set; } = "";

    [Required(ErrorMessage = "Choose a country.")]
    [Display(Name = "Country")]
    public string? CountryCode { get; set; }

    [StringLength(100)]
    [Display(Name = "Region (optional)")]
    public string? Region { get; set; }

    [Required(ErrorMessage = "Historical background is required.")]
    [Display(Name = "Historical background")]
    public string HistoricalBackground { get; set; } = "";

    [Required(ErrorMessage = "Architecture and significance is required.")]
    [Display(Name = "Architecture and significance")]
    public string ArchitectureSignificance { get; set; } = "";

    [Display(Name = "Cultural background")]
    public string? CulturalBackground { get; set; }
    [Display(Name = "The story")]
    public string? Story { get; set; }

    /// <summary>Preview list for redisplaying the form. The saved document determines which images are retained.</summary>
    public string? ImagesCsv { get; set; }
    public string? CoverImage { get; set; }
    public bool UseNewCover { get; set; }

    /// <summary>
    /// Images the admin ticked for removal. A list rather than a comma-separated string, because every ticked
    /// check box posts one value under the same field name.
    /// </summary>
    public List<string> RemoveImages { get; set; } = new();

    /// <summary>Image files chosen in the upload control; each one is validated and stored by the asset store.</summary>
    [Display(Name = "Add photographs")]
    public List<IFormFile>? Photos { get; set; }
    public List<PhotoInput> NewNotes { get; set; } = [];
    public List<PhotoInput> Notes { get; set; } = [];

    /// <summary>Short facts for the site page, one per line.</summary>
    [Display(Name = "Facts")]
    public string? FactsText { get; set; }

    /// <summary>Optional film about the site.</summary>
    [Display(Name = "Film")]
    public string? Video { get; set; }

    /// <summary>Optional illustrated explainer film, such as "/videos/explainers/angkor-wat.webm".</summary>
    [Display(Name = "Explainer film")]
    public string? ExplainerVideo { get; set; }

    /// <summary>Timeline rows, one per line, written as "year | text".</summary>
    [Display(Name = "Timeline")]
    public string? TimelineText { get; set; }

    /// <summary>A quotation for the history chapter, written as "text | source".</summary>
    [Display(Name = "Quotation")]
    public string? QuoteText { get; set; }

    /// <summary>Optional name of the guide associated with the site.</summary>
    [Display(Name = "Guide")]
    public string? GuideName { get; set; }

    /// <summary>Latitude and longitude as typed; kept as strings so an invalid value can be shown back to the admin.</summary>
    [Display(Name = "Latitude")]
    public string? Lat { get; set; }
    [Display(Name = "Longitude")]
    public string? Lon { get; set; }

    /// <summary>True when the entry belongs to "Other heritage locations" instead of "Sites".</summary>
    public bool IsAssociated { get; set; }

    /// <summary>True when the site is one of the "Featured places" of the homepage.</summary>
    public bool ShowOnHomepage { get; set; }

    /// <summary>
    /// Fills a form from a stored site: the "edit" form opens with exactly the values that are in the database.
    /// </summary>
    public static SiteInput FromSite(HeritageSite site) => new()
    {
        Id = site.Id,
        Revision = site.Revision,
        Name = site.Name,
        Slug = site.Slug,
        Category = site.Category,
        Location = site.Location,
        CountryCode = site.CountryCode,
        Region = site.Region,
        HistoricalBackground = site.HistoricalBackground,
        ArchitectureSignificance = site.ArchitectureSignificance,
        CulturalBackground = site.CulturalBackground,
        Story = site.Story,
        CoverImage = site.CoverImage ?? site.Images.FirstOrDefault(),
        Notes = site.PhotoNotes.Select(n => new PhotoInput
        {
            Url = n.Url, Description = n.Description, Credit = n.Credit, Source = n.Source,
            FocusX = n.FocusX, FocusY = n.FocusY
        }).ToList(),
        ImagesCsv = string.Join(", ", site.Images),
        FactsText = string.Join("\n", site.Facts),
        Video = site.Video,
        ExplainerVideo = site.ExplainerVideo,
        TimelineText = string.Join("\n", site.Timeline.Select(point => $"{point.Year} | {point.Text}")),
        QuoteText = site.Quote is null ? "" : $"{site.Quote.Text} | {site.Quote.Source}",
        GuideName = site.GuideName,
        Lat = site.Lat?.ToString(CultureInfo.InvariantCulture),
        Lon = site.Lon?.ToString(CultureInfo.InvariantCulture),
        IsAssociated = site.IsAssociated,
        ShowOnHomepage = site.HomePlace is not null
    };

    /// <summary>Splits a comma-separated list and drops empty entries and surrounding spaces.</summary>
    public static List<string> SplitList(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? new List<string>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Splits a textarea into its non-empty, trimmed lines.</summary>
    public static List<string> SplitLines(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(line => line.Length > 0).ToList();

    /// <summary>Reject an incomplete row before uploading files or replacing any published text.</summary>
    public List<EditResult> ParseHistory(out List<TimelinePoint> timeline, out Epigraph? quote)
    {
        var problems = new List<EditResult>();
        timeline = [];
        quote = null;
        var lines = (TimelineText ?? "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            // Count blank lines for accurate feedback. A second separator belongs to the description.
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var parts = lines[i].Split('|', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                problems.Add(EditResult.Invalid(nameof(TimelineText), $"Timeline line {i + 1} needs both year | text."));
                continue;
            }
            timeline.Add(new TimelinePoint { Year = parts[0], Text = parts[1] });
        }

        // Blank is an intentional removal. Nonblank input needs a complete attribution.
        if (!string.IsNullOrWhiteSpace(QuoteText))
        {
            var parts = QuoteText.Split('|', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
                problems.Add(EditResult.Invalid(nameof(QuoteText), "Enter both quotation | source."));
            else quote = new Epigraph { Text = parts[0], Source = parts[1] };
        }
        return problems;
    }
}

public sealed class PhotoInput
{
    public string? Url { get; set; }
    public string? Description { get; set; }
    public string? Credit { get; set; }
    public string? Source { get; set; }
    public int FocusX { get; set; } = 50;
    public int FocusY { get; set; } = 50;

    public bool Valid => Description?.Trim().Length is >= 3 and <= 300 &&
        Credit?.Trim().Length is not (1 or > 150) && Source?.Trim().Length is not (1 or > 400) &&
        FocusX is >= 0 and <= 100 && FocusY is >= 0 and <= 100;

    /// <summary>Joins the description typed in the form to the address of its photograph.</summary>
    public PhotoNote Attach(string url) =>
        new(url, Description!.Trim(), Credit?.Trim() ?? "", Source?.Trim() ?? "", FocusX, FocusY);
}
