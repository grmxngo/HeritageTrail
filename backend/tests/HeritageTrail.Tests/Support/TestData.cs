using System.Text.Json;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>
/// Reads the reference lists in Data/ and the seed files, so that a rule can be checked against every record
/// instead of one example. Countries come from ISO 3166 and clock offsets from the IANA database, not from the
/// code under test.
/// </summary>
public static class TestData
{
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "backend", "src", "HeritageTrail.Web")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Workspace root not found.");
    }

    public static JsonElement Read(params string[] path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine([Root, .. path])));
        return document.RootElement.Clone();
    }

    public static JsonElement Seed(string file) =>
        Read("backend", "src", "HeritageTrail.Web", "Content", "Seed", file);

    private static JsonElement Reference(string file) =>
        Read("backend", "tests", "HeritageTrail.Tests", "Data", file);

    public static TheoryData<string, string, string> Countries()
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var row in Reference("countries.json").EnumerateArray())
            rows.Add(Text(row, "code"), Text(row, "alpha3"), Text(row, "name"));
        return rows;
    }

    /// <summary>Zone id and its offset from UTC in minutes on 15 January and 15 July 2030.</summary>
    public static TheoryData<string, int, int> TimeZones()
    {
        var rows = new TheoryData<string, int, int>();
        foreach (var row in Reference("time-zones.json").EnumerateArray())
            rows.Add(Text(row, "zone"), row.GetProperty("january").GetInt32(), row.GetProperty("july").GetInt32());
        return rows;
    }

    public static TheoryData<string> SiteSlugs() => Strings(Seed("sites.json").EnumerateArray().Select(s => Text(s, "Slug")));

    public static TheoryData<string> EventSlugs() =>
        Strings(Seed("programmes.json").EnumerateArray().Select(p => Text(p.GetProperty("Programme"), "Slug")));

    public static TheoryData<string> AboutSlugs() =>
        Strings(Seed("organisation.json").GetProperty("AboutPages").EnumerateArray().Select(p => Text(p, "Slug")));

    public static TheoryData<string> Categories() =>
        Strings(Seed("organisation.json").GetProperty("Categories").EnumerateArray().Select(c => c.GetString()!));

    /// <summary>Every file the website may request: originals, previews, films and film posters.</summary>
    public static TheoryData<string> MediaFiles()
    {
        var media = Path.Combine(Root, "docker", "media");
        return Strings(Directory.EnumerateFiles(media, "*", SearchOption.AllDirectories)
            .Select(file => "/" + Path.GetRelativePath(media, file).Replace(Path.DirectorySeparatorChar, '/')));
    }

    public static TheoryData<string> MediaOriginals() => Strings(File.ReadLines(
        Path.Combine(Root, "backend", "src", "HeritageTrail.Web", "Content", "media-library.txt")));

    public static string Text(JsonElement row, string name) => row.GetProperty(name).GetString()!;

    private static TheoryData<string> Strings(IEnumerable<string> values)
    {
        var rows = new TheoryData<string>();
        foreach (var value in values.Distinct()) rows.Add(value);
        return rows;
    }
}
