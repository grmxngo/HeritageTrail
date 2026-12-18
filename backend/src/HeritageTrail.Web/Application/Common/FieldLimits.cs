using System.Collections.Frozen;

namespace HeritageTrail.Web.Application.Common;

/// <summary>
/// Loads maximum field lengths from <c>shared/contracts/fields.json</c> so backend validation stays locked to the
/// single shared contract registry used by the frontend and audit suite.
/// </summary>
public static class FieldLimits
{
    private static readonly FrozenDictionary<(string Page, string Field), int> Limits =
        DomainContracts.Read("fields.json").EnumerateArray().ToFrozenDictionary(
            entry => (entry.GetProperty("page").GetString()!, entry.GetProperty("field").GetString()!),
            entry => entry.GetProperty("max").GetInt32());

    /// <summary>Returns the configured maximum length for (<paramref name="page"/>, <paramref name="field"/>).</summary>
    public static int Max(string page, string field)
    {
        if (Limits.TryGetValue((page, field), out var max))
            return max;

        throw new InvalidOperationException($"Missing field limit contract for ({page}, {field}).");
    }
}
