using System.Collections.Frozen;
using System.Text.Json;

namespace HeritageTrail.Web.Application.Common;

/// <summary>
/// Loads maximum field lengths from <c>shared/contracts/fields.json</c> so backend validation stays locked to the
/// single shared contract registry used by the frontend and audit suite.
/// </summary>
public static class FieldLimits
{
    private static readonly Lazy<FrozenDictionary<(string Page, string Field), int>> Limits = new(Load);

    /// <summary>Returns the configured maximum length for (<paramref name="page"/>, <paramref name="field"/>).</summary>
    public static int Max(string page, string field)
    {
        if (Limits.Value.TryGetValue((page, field), out var max))
            return max;

        throw new InvalidOperationException($"Missing field limit contract for ({page}, {field}).");
    }

    private static FrozenDictionary<(string Page, string Field), int> Load()
    {
        var path = ResolvePath();
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var map = new Dictionary<(string Page, string Field), int>();

        foreach (var entry in document.RootElement.EnumerateArray())
        {
            var page = entry.GetProperty("page").GetString() ?? "";
            var field = entry.GetProperty("field").GetString() ?? "";
            var max = entry.GetProperty("max").GetInt32();
            map[(page, field)] = max;
        }

        return map.ToFrozenDictionary();
    }

    private static string ResolvePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var shared = Path.Combine(dir.FullName, "shared", "contracts", "fields.json");
            if (File.Exists(shared)) return shared;
            dir = dir.Parent;
        }

        var baseCopy = Path.Combine(AppContext.BaseDirectory, "Content", "contracts", "fields.json");
        if (File.Exists(baseCopy)) return baseCopy;

        var cwdCopy = Path.Combine(Directory.GetCurrentDirectory(), "Content", "contracts", "fields.json");
        if (File.Exists(cwdCopy)) return cwdCopy;

        throw new FileNotFoundException("Could not locate shared/contracts/fields.json.");
    }
}
