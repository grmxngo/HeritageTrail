namespace HeritageTrail.Web.Configuration;

/// <summary>API-only configuration. Leave both values empty for the offline demo.</summary>
public sealed class EmailSettings
{
    public string ApiKey { get; init; } = "";
    public string From { get; init; } = "";
    public bool Enabled => ApiKey.Length > 0;
}
