using HeritageTrail.Web.Infrastructure.Email;

namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Loads the configuration of the current environment (Program.cs, step 2).
/// </summary>
/// <remarks>
/// Two layers, the second winning over the first:
/// <list type="number">
/// <item>Content/config/environments.json — the "Staging" or "Production" section selected by ASPNETCORE_ENVIRONMENT.</item>
/// <item>HT_* environment variables — ports, database name, folders, public address and storage, so the same
/// build can run manually, in tests and in Docker with different values.</item>
/// </list>
/// Infrastructure credentials are supplied by the runtime configuration.
/// </remarks>
public static class EnvironmentConfiguration
{
    /// <summary>Reads both layers and returns the resulting <see cref="EnvironmentConfig"/>.</summary>
    public static EnvironmentConfig Load(WebApplicationBuilder builder)
    {
        // Layer 1: the JSON file. It is required; a missing file is a deployment mistake and must stop the start.
        builder.Configuration.AddJsonFile("Content/config/environments.json", optional: false, reloadOnChange: true);

        // Pick the section for the current environment name; an unknown name means ASPNETCORE_ENVIRONMENT is wrong.
        var envName = builder.Environment.EnvironmentName;
        var envConfig = builder.Configuration.GetSection($"environments:{envName}").Get<EnvironmentConfig>()
            ?? throw new InvalidOperationException(
                $"Missing 'environments:{envName}' in Content/config/environments.json. Set ASPNETCORE_ENVIRONMENT to Staging or Production.");

        // Layer 2: each variable overrides one value when it is set. "with" copies the record with changed
        // properties, which keeps the record immutable.
        if (int.TryParse(Environment.GetEnvironmentVariable("HT_MONGO_PORT"), out var htMongoPort))
            envConfig = envConfig with { MongoPort = htMongoPort };
        if (Environment.GetEnvironmentVariable("HT_DB_NAME") is { Length: > 0 } htDb)
            envConfig = envConfig with { Database = htDb };
        if (Environment.GetEnvironmentVariable("HT_SEED") is { Length: > 0 } htSeed)
            envConfig = envConfig with { SeedMode = htSeed };
        if (Environment.GetEnvironmentVariable("HT_UPLOADS") is { Length: > 0 } htUploads)
            envConfig = envConfig with { Uploads = htUploads };
        if (Environment.GetEnvironmentVariable("HT_MAIL") is { Length: > 0 } htMail)
            envConfig = envConfig with { MailOutbox = htMail };

        envConfig = envConfig with { Storage = IntegrationConfiguration.Storage(builder.Configuration, envConfig.Storage) };

        // The public address drives redirects to the website and is the only origin allowed to call the API.
        if (Environment.GetEnvironmentVariable("HT_PUBLIC_URL") is { Length: > 0 } publicUrl)
            envConfig = envConfig with { PublicSiteUrl = publicUrl, CorsOrigins = new[] { publicUrl } };
        return envConfig;
    }
}
