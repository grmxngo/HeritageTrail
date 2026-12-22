using System.Text.Json;
using System.Text.Json.Serialization;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Application.Sites;

namespace HeritageTrail.Web.Infrastructure.Persistence;

// JSON stores stable slugs and local times. Only the initial load creates IDs and UTC dates.
internal sealed record SeedContent(Category[] Categories, HeritageSite[] Sites, Event[] Events,
    GalleryItem[] Gallery, AboutPage[] AboutPages, ContactInfo Contact)
{
    private sealed record Organisation(string[] Categories, AboutPage[] AboutPages, ContactInfo Contact);
    private sealed record Schedule(string SiteSlug, int DayOffset, TimeOnly Start, TimeOnly End, Event Programme, TimeOnly? Meeting = null,
        string? Weekday = null);
    private sealed record Photograph(string RefSlug, GalleryItem Photo);

    private static readonly JsonSerializerOptions Json = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static T Read<T>(IWebHostEnvironment env, string file)
    {
        var path = Path.Combine(env.ContentRootPath, "Content", "Seed", file);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException($"Empty seed file: {file}");
    }

    public static AboutPage[] AboutDefaults(IWebHostEnvironment env) => Read<Organisation>(env, "organisation.json").AboutPages;

    public static HeritageSite[] SiteDefaults(IWebHostEnvironment env) => Read<HeritageSite[]>(env, "sites.json");

    public static SeedContent Load(IWebHostEnvironment env)
    {
        var organisation = Read<Organisation>(env, "organisation.json");
        var categories = organisation.Categories.Select(name => new Category { Name = name }).ToArray();
        var sites = SiteDefaults(env);

        foreach (var site in sites)
        {
            if (site.CountryCode is null || !SiteSearch.Countries.ContainsKey(site.CountryCode))
                throw new InvalidDataException($"Unknown country for {site.Slug}.");
            site.SearchText = SiteSearch.Text(site.Name, site.Location, site.CountryCode, site.Region);
        }
        var siteIds = sites.ToDictionary(site => site.Slug, site => site.Id);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var events = Read<Schedule[]>(env, "programmes.json").Select(schedule =>
        {
            var programme = schedule.Programme;
            var date = today.AddDays(schedule.DayOffset);
            // Some venues only open on certain days, so the date moves on to the next suitable weekday.
            if (schedule.Weekday is { } weekday)
                while (date.DayOfWeek != Enum.Parse<DayOfWeek>(weekday)) date = date.AddDays(1);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(programme.TimeZone);
            programme.SiteId = siteIds[schedule.SiteSlug];
            programme.StartDate = VenueTimeZones.ToUtc(date.ToDateTime(schedule.Start), zone);
            if (schedule.Meeting is { } meeting)
            {
                if (meeting >= schedule.Start) throw new InvalidDataException("Arrival must precede the programme.");
                programme.MeetingDate = VenueTimeZones.ToUtc(date.ToDateTime(meeting), zone);
            }
            programme.EndDate = VenueTimeZones.ToUtc(date.ToDateTime(schedule.End), zone);
            return programme;
        }).ToArray();

        var eventIds = events.ToDictionary(item => item.Slug, item => item.Id);
        var gallery = Read<Photograph[]>(env, "gallery.json").Select(entry =>
        {
            var photo = entry.Photo;
            photo.RefId = photo.RefType switch
            {
                "site" => siteIds[entry.RefSlug],
                "event" => eventIds[entry.RefSlug],
                _ => throw new InvalidDataException($"Unknown photo source: {photo.RefType}")
            };
            return photo;
        }).ToArray();

        return new SeedContent(categories, sites, events, gallery, organisation.AboutPages, organisation.Contact);
    }
}
