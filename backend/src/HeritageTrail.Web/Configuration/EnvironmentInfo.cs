namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Tells the running application which environment it is in and hands it that environment's configuration.
/// Views inject it when they need the public site address or want to know whether they are in Staging.
/// </summary>
public sealed class EnvironmentInfo
{
    public EnvironmentInfo(IWebHostEnvironment host, EnvironmentConfig config)
    {
        Name = host.EnvironmentName;
        Config = config;
    }

    /// <summary>"Staging" or "Production", taken from ASPNETCORE_ENVIRONMENT.</summary>
    public string Name { get; }

    /// <summary>The configuration of the current environment.</summary>
    public EnvironmentConfig Config { get; }

    /// <summary>True in Staging; the layout then adds a noindex meta tag so test pages stay out of search engines.</summary>
    public bool IsStaging => string.Equals(Name, EnvironmentNames.Staging, StringComparison.OrdinalIgnoreCase);
}
