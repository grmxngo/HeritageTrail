using System.Diagnostics.CodeAnalysis;

namespace HeritageTrail.Web.Models;

/// <summary>
/// Time-zone helpers for programmes.
/// </summary>
/// <remarks>
/// A programme is stored as two UTC instants plus the IANA id of the zone of its venue ("Asia/Phnom_Penh").
/// That pair is enough for every page to print the clock time the visitors will see on their own watches,
/// wherever the server or the browser happens to be. Storing the typed clock time as if it were UTC would
/// shift an Angkor dawn walk by seven hours.
/// </remarks>
public static class VenueTimeZones
{
    /// <summary>Zones offered first in the admin form: the ones the seeded venues are in, with a readable label.</summary>
    public static readonly IReadOnlyList<(string Id, string Label)> Common = new[]
    {
        ("UTC", "UTC"),
        ("Africa/Cairo", "Cairo · Egypt"),
        ("America/Lima", "Lima · Peru"),
        ("America/Merida", "Yucatán · Mexico"),
        ("Asia/Amman", "Amman · Jordan"),
        ("Asia/Colombo", "Colombo · Sri Lanka"),
        // Windows files Vietnam under Bangkok, so its own zone is named here.
        ("Asia/Ho_Chi_Minh", "Ho Chi Minh City · Vietnam"),
        ("Asia/Jakarta", "Jakarta · Indonesia"),
        ("Asia/Kolkata", "Kolkata · India"),
        ("Asia/Phnom_Penh", "Phnom Penh · Cambodia"),
        ("Asia/Shanghai", "Shanghai · China"),
        ("Asia/Tokyo", "Tokyo · Japan"),
        ("Europe/Athens", "Athens · Greece"),
        ("Europe/Istanbul", "Istanbul · Türkiye"),
        ("Europe/London", "London · United Kingdom"),
        ("Europe/Madrid", "Madrid · Spain"),
        ("Europe/Rome", "Rome · Italy"),
        ("Pacific/Easter", "Easter Island · Chile"),
    };

    /// <summary>
    /// Every other zone the operating system knows, as IANA ids, sorted. Windows names such as "Romance Standard
    /// Time" are converted so that the database only ever holds ids that browsers and the public site understand.
    /// </summary>
    public static IReadOnlyList<string> Others()
    {
        var common = Common.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var others = new List<string>();
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
        {
            var id = zone.HasIanaId ? zone.Id
                : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : null;
            if (id is not null && id.Contains('/') && common.Add(id)) others.Add(id);
        }
        others.Sort(StringComparer.Ordinal);
        return others;
    }

    /// <summary>Trims the id and falls back to "UTC" when the field is empty.</summary>
    public static string Normalize(string? id) => string.IsNullOrWhiteSpace(id) ? "UTC" : id.Trim();

    /// <summary>
    /// Finds the zone for an IANA id. Accepts "UTC" and ids that contain a slash; anything else ("Mars/Olympus_Mons")
    /// is refused before it reaches the database.
    /// </summary>
    public static bool TryResolve(string? id, [NotNullWhen(true)] out TimeZoneInfo? zone)
    {
        id = Normalize(id);
        zone = null;
        return (id == "UTC" || id.Contains('/')) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out zone);
    }

    /// <summary>Converts a UTC instant to the clock time of <paramref name="timeZone"/>; unknown zones fall back to UTC.</summary>
    public static DateTime Local(DateTime utc, string? timeZone) =>
        TryResolve(timeZone, out var zone) ? TimeZoneInfo.ConvertTimeFromUtc(utc, zone) : utc;

    /// <summary>
    /// Converts a clock time read in <paramref name="zone"/> to the UTC instant it stands for.
    /// The DateTime arrives without a Kind (it was parsed from text), so it is marked as "local time of the zone"
    /// before converting. Throws <see cref="ArgumentException"/> for a clock time that does not exist on that date
    /// (the missing hour of a spring-forward change); the caller turns that into a form message.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
}
