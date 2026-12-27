namespace HeritageTrail.Web.Configuration;

/// <summary>Application settings shared by the API and staff console.</summary>
public sealed record EnvironmentConfig
{
    public required string Database { get; init; }
    public required string PublicSiteUrl { get; init; }
    public required StorageConfig Storage { get; init; }
    public string SeedMode { get; init; } = "Once";

    /// <summary>Reads the settings once at start. A wrong value stops the server with a clear message.</summary>
    public static EnvironmentConfig Load(IConfiguration values)
    {
        var site = IntegrationConfiguration.HttpUri(values["HT_PUBLIC_URL"] ?? "", "HT_PUBLIC_URL");
        if (site.AbsolutePath != "/") throw new InvalidOperationException("HT_PUBLIC_URL must be an origin.");
        if (!site.IsLoopback && site.Scheme != "https" && IntegrationConfiguration.Email(values) is not null)
            throw new InvalidOperationException("Use HTTPS for external reset links.");
        var mode = values["HT_SEED"] ?? "Once";
        if (mode is not ("Once" or "Catalogue" or "Demo" or "None")) throw new InvalidOperationException("HT_SEED must be Once, Catalogue, Demo or None.");
        return new EnvironmentConfig
        {
            Database = values["HT_DB_NAME"] ?? "heritagetrail",
            PublicSiteUrl = site.GetLeftPart(UriPartial.Authority),
            SeedMode = mode,
            Storage = IntegrationConfiguration.Storage(values)
        };
    }
}
