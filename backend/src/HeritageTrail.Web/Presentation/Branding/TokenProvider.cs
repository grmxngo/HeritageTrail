using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Presentation.Branding;

/// <summary>
/// Reads shared/design/tokens.json and compiles CSS custom properties for the admin console.
/// </summary>
public sealed class TokenProvider
{
    private readonly JsonObject _root;

    public TokenProvider(IWebHostEnvironment env)
    {
        // Prefer the file in the source checkout; a published deployment carries a copy under Content/design.
        var shared = Path.Combine(WorkspacePaths.RepositoryRoot(env), "shared", "design", "tokens.json");
        var path = File.Exists(shared) ? shared : Path.Combine(env.ContentRootPath, "Content", "design", "tokens.json");
        _root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    /// <summary>
    /// Builds a CSS rule such as <c>:root{--color-bg:#f7f8f4;--font-body:…;}</c>. Every group becomes one family
    /// of custom properties: color → --color-*, fonts → --font-*, fluid sizes → --fs-*, and so on. The admin
    /// stylesheets then only use var(--color-bg) etc., so a change in tokens.json restyles the console.
    /// </summary>
    public string ToCss()
    {
        var sb = new StringBuilder(":root{");
        AddGroup(sb, "color-", _root["color"]?.AsObject());
        AddGroup(sb, "color-", _root["semantic"]?.AsObject());
        AddGroup(sb, "font-", _root["fonts"]?.AsObject());
        AddGroup(sb, "fs-", _root["fluid"]?["fs"]?.AsObject());
        AddGroup(sb, "space-", _root["fluid"]?["space"]?.AsObject());
        AddGroup(sb, "radius-", _root["radius"]?.AsObject());
        AddGroup(sb, "shadow-", _root["shadow"]?.AsObject());
        AddGroup(sb, "z-", _root["z"]?.AsObject());
        AddGroup(sb, "motion-", _root["motion"]?.AsObject());
        AddGroup(sb, "ui-", _root["ui"]?.AsObject());

        // The layout group has three single values that are used directly by name.
        if (_root["layout"] is JsonObject layout)
        {
            AppendVar(sb, "--gutter", layout["gutter"]);
            AppendVar(sb, "--maxw", layout["maxWidth"]);
            AppendVar(sb, "--grid-min", layout["gridMin"]);
        }

        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>Writes every key of one group as "--{prefix}{kebab-key}: value;".</summary>
    private static void AddGroup(StringBuilder sb, string prefix, JsonObject? group)
    {
        if (group is null)
        {
            return;
        }

        foreach (var (key, value) in group)
        {
            AppendVar(sb, "--" + prefix + CssNaming.Kebab(key), value);
        }
    }

    /// <summary>Appends one declaration when the value is a plain string, number or boolean.</summary>
    private static void AppendVar(StringBuilder sb, string name, JsonNode? value)
    {
        if (value is JsonValue jsonValue)
        {
            sb.Append(name).Append(':').Append(RawValue(jsonValue)).Append(';');
        }
    }

    /// <summary>Strings are written without their JSON quotes; numbers and flags keep their JSON spelling.</summary>
    private static string RawValue(JsonValue value) =>
        value.GetValueKind() == System.Text.Json.JsonValueKind.String
            ? value.GetValue<string>()
            : value.ToJsonString();
}

/// <summary>Turns camelCase token names into the kebab-case CSS uses.</summary>
public static partial class CssNaming
{
    [GeneratedRegex("(?<!^)([A-Z])")]
    private static partial Regex UpperRegex();

    /// <summary>"inkMuted" → "ink-muted".</summary>
    public static string Kebab(string name) => UpperRegex().Replace(name, "-$1").ToLowerInvariant();
}
