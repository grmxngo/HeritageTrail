using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

/// <summary>Both suggestions and directory pages go through the same site query.</summary>
public static class SiteSearch
{
    // Region names and codes come from the runtime's globalization data, including countries
    // without an existing site. Numeric aggregate regions are not publication choices.
    public static IReadOnlyDictionary<string, RegionInfo> Countries { get; } =
        CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(c => new RegionInfo(c.Name))
            .Where(r => r.TwoLetterISORegionName.Length == 2 && r.ThreeLetterISORegionName.Length == 3)
            .DistinctBy(r => r.TwoLetterISORegionName)
            .OrderBy(r => r.EnglishName, StringComparer.Ordinal)
            .ToDictionary(r => r.TwoLetterISORegionName);

    private static readonly Dictionary<string, string> Names = BuildNames();

    private static Dictionary<string, string> BuildNames()
    {
        var names = new Dictionary<string, string>();
        foreach (var (code, region) in Countries)
        {
            names[Fold(code)] = code;
            names[Fold(region.ThreeLetterISORegionName)] = code;
            names[Fold(region.EnglishName)] = code;
        }
        foreach (var (code, variants) in new Dictionary<string, string[]>
        {
            ["GB"] = ["UK", "United Kingdom", "Britain", "Great Britain"],
            ["TR"] = ["Turkey", "Türkiye"],
            ["US"] = ["USA", "United States", "United States of America"],
            ["VN"] = ["Viet Nam", "Vietnam"],
            ["MM"] = ["Burma", "Myanmar"],
            ["CZ"] = ["Czech Republic", "Czechia"],
            ["AE"] = ["UAE"],
            // The runtime writes these with "&", "St." or a short form, so add the usual names.
            ["BA"] = ["Bosnia and Herzegovina"],
            ["ST"] = ["Sao Tome and Principe"],
            ["AG"] = ["Antigua and Barbuda"],
            ["TT"] = ["Trinidad and Tobago"],
            ["LC"] = ["Saint Lucia"],
            ["KN"] = ["Saint Kitts and Nevis"],
            ["VC"] = ["Saint Vincent and the Grenadines"],
            ["CG"] = ["Republic of the Congo"],
            ["CD"] = ["Democratic Republic of the Congo"],
            ["PS"] = ["Palestine"]
        })
            foreach (var variant in variants) names[Fold(variant)] = code;
        return names;
    }

    // Keep punctuation literal in place names. Only complete, dotted abbreviations are compacted.
    public static string? Country(string folded)
    {
        if (Regex.IsMatch(folded, @"\A[a-z](?:\.[a-z]){1,2}\.?\z"))
            folded = folded.Replace(".", "");
        return Names.GetValueOrDefault(folded);
    }

    public static string Fold(string value)
    {
        var text = new StringBuilder();
        foreach (var rune in value.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark) continue;
            if (Rune.IsWhiteSpace(rune))
            {
                if (text.Length > 0 && text[^1] != ' ') text.Append(' ');
                continue;
            }
            text.Append(rune.Value switch
            {
                'ı' => "i", 'ß' or 'ẞ' => "ss", 'ø' or 'Ø' => "o", 'ł' or 'Ł' => "l",
                '’' or '‘' => "'", _ => Rune.ToLowerInvariant(rune).ToString()
            });
        }
        return text.ToString().TrimEnd();
    }

    // The separator cannot occur in a folded query. A phrase cannot span two unrelated fields.
    public static string Text(string name, string location, string? code, string? subdivision) =>
        string.Join('\n', Fold(name), Fold(location), Fold(subdivision ?? ""),
            code != null && Countries.TryGetValue(code, out var region) ? Fold(region.EnglishName) : "");

    public static FilterDefinition<HeritageSite> Filter(string query)
    {
        var filter = Builders<HeritageSite>.Filter;
        var folded = Fold(query);
        if (folded.Length == 0) return filter.Where(_ => false);
        if (Country(folded) is { } code) return filter.Eq(s => s.CountryCode, code);
        var pattern = InputRules.LiteralSearch(folded);
        // A category name such as "temple" is a natural search, so it is matched as well.
        return filter.Or(
            filter.Regex(s => s.SearchText, new BsonRegularExpression(pattern)),
            filter.Regex(s => s.Category, new BsonRegularExpression(pattern, "i")));
    }
}
