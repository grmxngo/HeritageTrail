namespace HeritageTrail.Web.Configuration;

/// <summary>Validated Gmail sender credentials.</summary>
public sealed class EmailSettings
{
    public required string From { get; init; }
    public required string Password { get; init; }
    public string Host => "smtp.gmail.com";
    public int Port => 587;
}
