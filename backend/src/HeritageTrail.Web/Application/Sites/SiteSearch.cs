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

    // "Japanese castle" asks for a castle in Japan. "Roman" is left out: it means a period, not Italy.
    private static readonly Dictionary<string, string> Adjectives = new()
    {
        ["american"] = "US", ["australian"] = "AU", ["austrian"] = "AT", ["brazilian"] = "BR", ["british"] = "GB", ["burmese"] = "MM",
        ["cambodian"] = "KH", ["chilean"] = "CL", ["chinese"] = "CN", ["croatian"] = "HR", ["czech"] = "CZ", ["danish"] = "DK",
        ["dutch"] = "NL", ["egyptian"] = "EG", ["english"] = "GB", ["ethiopian"] = "ET", ["french"] = "FR", ["german"] = "DE",
        ["greek"] = "GR", ["hungarian"] = "HU", ["indian"] = "IN", ["indonesian"] = "ID", ["iranian"] = "IR", ["iraqi"] = "IQ",
        ["irish"] = "IE", ["italian"] = "IT", ["japanese"] = "JP", ["jordanian"] = "JO", ["korean"] = "KR", ["laotian"] = "LA",
        ["malaysian"] = "MY", ["mexican"] = "MX", ["moroccan"] = "MA", ["nepalese"] = "NP", ["peruvian"] = "PE", ["philippine"] = "PH",
        ["polish"] = "PL", ["portuguese"] = "PT", ["russian"] = "RU", ["scottish"] = "GB", ["spanish"] = "ES", ["swedish"] = "SE",
        ["swiss"] = "CH", ["syrian"] = "SY", ["thai"] = "TH", ["tunisian"] = "TN", ["turkish"] = "TR", ["vietnamese"] = "VN"
    };

    // The runtime knows no continents. Countries on two continents stand in both.
    private static readonly Dictionary<string, string[]> Continents = BuildContinents();

    private static Dictionary<string, string[]> BuildContinents()
    {
        const string asia = "AE AF AM AZ BD BH BN BT CN CY GE HK ID IL IN IQ IR JO JP KG KH KP KR KW KZ LA LB LK MM MN MO MV MY NP OM PH PK PS QA RU SA SG SY TH TJ TL TM TR TW UZ VN YE";
        const string europe = "AD AL AT AX BA BE BG BY CH CY CZ DE DK EE ES FI FO FR GB GG GI GR HR HU IE IM IS IT JE LI LT LU LV MC MD ME MK MT NL NO PL PT RO RS RU SE SI SJ SK SM TR UA VA XK";
        const string africa = "AO BF BI BJ BW CD CF CG CI CM CV DJ DZ EG EH ER ET GA GH GM GN GQ GW KE KM LR LS LY MA MG ML MR MU MW MZ NA NE NG RE RW SC SD SH SL SN SO SS ST SZ TD TG TN TZ UG YT ZA ZM ZW";
        const string north = "AG AI AW BB BL BM BQ BS BZ CA CR CU CW DM DO GD GL GP GT HN HT JM KN KY LC MF MQ MS MX NI PA PM PR SV SX TC TT US VC VG VI";
        const string south = "AR BO BR CL CO EC FK GF GY PE PY SR UY VE";
        const string oceania = "AS AU CK FJ FM GU KI MH MP NC NF NR NU NZ PF PG PN PW SB TK TO TV UM VU WF WS";
        return new Dictionary<string, string>
        {
            ["asia"] = asia, ["asian"] = asia, ["europe"] = europe, ["european"] = europe, ["africa"] = africa, ["african"] = africa,
            ["america"] = north + " " + south, ["americas"] = north + " " + south, ["the americas"] = north + " " + south,
            ["north america"] = north, ["south america"] = south, ["oceania"] = oceania
        }.ToDictionary(entry => entry.Key, entry => entry.Value.Split(' '));
    }

    // Maps every code, English name and usual variant of a country to its two-letter code.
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

    /// <summary>Makes texts comparable: lower case, no accents, single spaces.</summary>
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
            text.Append(rune.Value is '’' or '‘' ? "'"
                : Slug.PlainLetter(rune.Value) ?? Rune.ToLowerInvariant(rune).ToString());
        }
        return text.ToString().TrimEnd();
    }

    // The separator cannot occur in a folded query. A phrase cannot span two unrelated fields.
    public static string Text(string name, string location, string? code, string? subdivision) =>
        string.Join('\n', Fold(name), Fold(location), Fold(subdivision ?? ""),
            code != null && Countries.TryGetValue(code, out var region) ? Fold(region.EnglishName) : "");

    /// <summary>Turns what a visitor typed into a database filter.</summary>
    /// <param name="query">The words of the visitor.</param>
    /// <param name="categories">The categories, so that a former name still finds the sites.</param>
    /// <param name="guide">Also read the text of the guides: "roman" or "moai" stands there, not in a name.</param>
    public static FilterDefinition<HeritageSite> Filter(string query, IReadOnlyCollection<Category>? categories = null, bool guide = false)
    {
        var filter = Builders<HeritageSite>.Filter;
        var folded = Fold(query);
        if (folded.Length == 0) return filter.Where(_ => false);
        // Every word must match, in any order, so "petra jordan" and "taj-mahal" both find their site.
        FilterDefinition<HeritageSite> All(List<string> words) =>
            words.Count == 0 ? filter.Where(_ => false) : filter.And(words.Select(word => Word(word, categories ?? [], guide)));

        var (codes, rest) = Region(folded);
        if (codes is null) return All(Words(folded));
        // A full country name means that country only: "Oman" must not find a Roman site.
        var there = filter.In(s => s.CountryCode, codes);
        if (rest.Count == 0) return there;
        // "Museums in Europe". A name may hold a country too, so a place with all the words is found as well.
        return guide ? there & All(rest) : (there & All(rest)) | All(Words(folded));
    }

    // The country or continent named in a folded search, and the other words. The longest name wins: "Papua New Guinea".
    private static (string[]? Codes, List<string> Words) Region(string folded)
    {
        var parts = folded.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        for (var size = Math.Min(parts.Length, 6); size > 0; size--)
            for (var at = 0; at + size <= parts.Length; at++)
            {
                var name = string.Join(' ', parts[at..(at + size)]);
                var codes = Continents.GetValueOrDefault(name) ?? (name.Length > 3 && Country(name) is { } country ? [country] : null);
                if (codes is null) continue;
                var rest = Words(string.Join(' ', [.. parts[..at], .. parts[(at + size)..]]));
                rest.RemoveAll(LinkingWords.Contains);
                return (codes, rest);
            }
        return (null, Words(folded));
    }

    // What a search asks for besides a country. A country alone stays what it is.
    private static List<string> Asked(string query)
    {
        var folded = Fold(query);
        return Region(folded).Words is { Count: > 0 } rest ? rest : Words(folded);
    }

    private static readonly char[] Breaks = [' ', '-', ','];

    // The words of a folded text. The small linking words carry no meaning in a search.
    private static List<string> Words(string folded)
    {
        var words = folded.Split(Breaks, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        if (words.Count > 1) words.RemoveAll(LinkingWords.Contains);
        // A fortress is listed under Forts. "Castles" also finds a castle.
        return [.. words
            .Select(word => word is "fortress" or "fortresses" ? "fort" : word)
            .Select(word => word.Length > 4 && word[^1] == 's' && word[^2] is not ('s' or 'u' or 'i') ? word[..^1] : word)];
    }

    /// <summary>How well a found site answers the search. The lowest number comes first.</summary>
    public static int Rank(string query, string name, string location, string category)
    {
        var words = Asked(query);
        var asked = string.Join(' ', words);
        var called = string.Join(' ', Words(Fold(name)));
        if (called == asked) return 0;
        if (called.StartsWith(asked, StringComparison.Ordinal)) return 1;
        if (words.All(called.Contains)) return 2;
        var place = Fold(location).Split(Breaks, StringSplitOptions.RemoveEmptyEntries);
        if (words.All(word => called.Contains(word) || place.Any(other => Begins(other, word)))) return 3;
        // What remains was found by its country or its category.
        return words.Any(Fold(category).Contains) ? 5 : 4;
    }

    /// <summary>Whether the title of a programme holds every word of the search.</summary>
    public static bool InTitle(string query, string title)
    {
        var words = Words(Fold(query));
        var known = Fold(title).Split(Breaks, StringSplitOptions.RemoveEmptyEntries);
        return words.Count > 0 && words.All(word => known.Any(other => Begins(other, word)));
    }

    // A kingdom stands in the address of a place and says nothing about its kings.
    private static bool Begins(string known, string word) =>
        known.StartsWith(word, StringComparison.Ordinal) && !(word == "king" && known == "kingdom");

    /// <summary>How far a search without a result is from this site: 0 is the same, null is not a likely typing mistake.</summary>
    public static int? Distance(string query, string searchText)
    {
        var asked = Asked(query);
        if (asked.Count == 0) return null;
        var fields = searchText.Split('\n');
        // "Machupicchu" and "tajmahl" miss a space, so the names are compared without spaces too.
        var joined = Typos(string.Concat(asked), string.Concat(Words(fields[0])));
        var known = fields.SelectMany(Words).ToList();
        var total = 0;
        foreach (var word in asked)
        {
            if (known.Select(other => Typos(word, other)).Min() is not { } typos) return joined;
            total += typos;
        }
        return joined < total ? joined : total;
    }

    // The number of wrong, missing, extra or swapped letters. Null when there are too many for a word of this length.
    private static int? Typos(string a, string b)
    {
        var allowed = a.Length switch { < 4 => 0, < 7 => 1, < 12 => 2, _ => 3 };
        if (Math.Abs(a.Length - b.Length) > allowed) return null;
        var cost = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) cost[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) cost[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                cost[i, j] = Math.Min(Math.Min(cost[i - 1, j], cost[i, j - 1]) + 1, cost[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    cost[i, j] = Math.Min(cost[i, j], cost[i - 2, j - 2] + 1);
            }
        return cost[a.Length, b.Length] <= allowed ? cost[a.Length, b.Length] : null;
    }

    private static readonly HashSet<string> LinkingWords = ["a", "and", "at", "in", "of", "the"];

    // The filter for one word of the search.
    private static FilterDefinition<HeritageSite> Word(string word, IReadOnlyCollection<Category> categories, bool guide)
    {
        var filter = Builders<HeritageSite>.Filter;
        var code = word.Length <= 3 ? Country(word) : Adjectives.GetValueOrDefault(word);
        // A search finds the words that begin with it, so "king" does not find the United Kingdom.
        // "ma" is the code of Morocco and also the start of "Machu Picchu": it finds both.
        var pattern = (char.IsAsciiLetterOrDigit(word[0]) ? @"\b" : "") + InputRules.LiteralSearch(word)
            // As in Begins.
            + (word == "king" ? "(?!dom)" : "");
        // A category name such as "temple" is a natural search, so it is matched as well.
        var text = filter.Regex(s => s.SearchText, new BsonRegularExpression(pattern))
            | filter.Regex(s => s.Category, new BsonRegularExpression(pattern, "i"));
        var renamed = categories.Where(c => c.FormerNames.Any(former => Fold(former).StartsWith(word, StringComparison.Ordinal))).Select(c => c.Name).ToList();
        if (renamed.Count > 0) text |= filter.In(s => s.Category, renamed);
        // Short words stand in every text and say nothing about the place.
        if (guide && word.Length > 3)
        {
            var written = new BsonRegularExpression(pattern, "i");
            text |= filter.Regex(s => s.HistoricalBackground, written) | filter.Regex(s => s.ArchitectureSignificance, written)
                | filter.Regex(s => s.CulturalBackground, written) | filter.Regex(s => s.Story, written)
                | filter.Regex("Facts", written);
        }
        return code is null ? text : text | filter.Eq(s => s.CountryCode, code);
    }
}
