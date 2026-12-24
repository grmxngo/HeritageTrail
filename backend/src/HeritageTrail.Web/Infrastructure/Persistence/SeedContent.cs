using System.Text.Json;
using System.Text.Json.Serialization;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using HeritageTrail.Web.Application.Sites;

namespace HeritageTrail.Web.Infrastructure.Persistence;

// JSON stores stable slugs and local times. Only the initial load creates IDs and UTC dates.
internal sealed record SeedContent(Category[] Categories, HeritageSite[] Sites, Event[] Events,
    GalleryItem[] Gallery, AboutPage[] AboutPages, ContactInfo Contact, SampleActivity Activity)
{
    private sealed record Organisation(string[] Categories, AboutPage[] AboutPages, ContactInfo Contact);
    private sealed record Schedule(string SiteSlug, int DayOffset, TimeOnly Start, TimeOnly End, Event Programme, TimeOnly? Meeting = null,
        string? Weekday = null);
    private sealed record Member(string Name, string Email, string Occupation, int DaysAgo, string? Organization = null);
    private sealed record Question(string Member, string Subject, string Message, int DaysAgo, string? Reply = null);
    private sealed record Letter(string Name, string Email, string Message, int DaysAgo);
    private sealed record Attendance(string Programme, string[] Members);
    private sealed record ActivityFile(Member[] Members, Question[] Queries, Letter[] Messages, Attendance[] Interests);
    private sealed record Photograph(string RefSlug, GalleryItem Photo);

    private static readonly JsonSerializerOptions Json = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    // Reads one content file. A missing or misspelled field stops the start instead of being ignored.
    private static T Read<T>(IWebHostEnvironment env, string file)
    {
        var path = Path.Combine(env.ContentRootPath, "Content", "Seed", file);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException($"Empty seed file: {file}");
    }

    /// <summary>The About pages as supplied with the project.</summary>
    public static AboutPage[] AboutDefaults(IWebHostEnvironment env) => Read<Organisation>(env, "organisation.json").AboutPages;

    /// <summary>The sites as supplied with the project.</summary>
    public static HeritageSite[] SiteDefaults(IWebHostEnvironment env) => Read<HeritageSite[]>(env, "sites.json");

    /// <summary>Joins the content files into records that are ready for an empty database.</summary>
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

        return new SeedContent(categories, sites, events, gallery, organisation.AboutPages, organisation.Contact,
            LoadActivity(env, eventIds));
    }

    // Starter members, questions, messages and registrations for a new database.
    private static SampleActivity LoadActivity(IWebHostEnvironment env, Dictionary<string, string> eventIds)
    {
        var file = Read<ActivityFile>(env, "activity.json");
        var now = DateTime.UtcNow;
        var hasher = new PasswordHasher<User>();
        var members = file.Members.Select(entry =>
        {
            var member = new User
            {
                Name = entry.Name, Email = entry.Email, Occupation = entry.Occupation,
                Organization = entry.Organization, CreatedAt = now.AddDays(-entry.DaysAgo)
            };
            // Nobody knows this password, so nobody can log in as a sample member.
            member.PasswordHash = hasher.HashPassword(member, Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
            return member;
        }).ToArray();
        var memberIds = members.ToDictionary(member => member.Email, member => member.Id);

        return new SampleActivity(members,
            [.. file.Queries.Select(entry => new MemberQuery
            {
                UserId = memberIds[entry.Member], Subject = entry.Subject, Message = entry.Message, Reply = entry.Reply,
                Status = entry.Reply is null ? DomainContracts.QueryOpen : DomainContracts.QueryAnswered,
                CreatedAt = now.AddDays(-entry.DaysAgo),
                RepliedAt = entry.Reply is null ? null : now.AddDays(-entry.DaysAgo / 2.0)
            })],
            [.. file.Messages.Select(entry => new ContactMessage
            {
                Name = entry.Name, Email = entry.Email, Message = entry.Message, CreatedAt = now.AddDays(-entry.DaysAgo)
            })],
            [.. file.Interests.SelectMany(entry => entry.Members.Select(member => new EventInterest
            {
                EventId = eventIds[entry.Programme], UserId = memberIds[member], CreatedAt = now.AddDays(-1)
            }))]);
    }
}

/// <summary>What the sample members did: questions, messages and registrations of interest.</summary>
internal sealed record SampleActivity(User[] Members, MemberQuery[] Queries, ContactMessage[] Messages, EventInterest[] Interests);
