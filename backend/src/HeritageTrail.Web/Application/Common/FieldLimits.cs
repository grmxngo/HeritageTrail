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
        var path = DomainContracts.ResolveContractPath("fields.json");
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
}
