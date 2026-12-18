namespace HeritageTrail.Web.Configuration;

/// <summary>Validated credentials for the Gmail sender.</summary>
public sealed class EmailSettings
{
    public required string From { get; init; }
    public required string GmailAppPassword { get; init; }
}
