namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Settings of one runtime environment (Staging or Production), read from Content/config/environments.json
/// and overridden by HT_* environment variables.
/// </summary>
public sealed record EnvironmentConfig
{
    /// <summary>Port of MongoDB when HT_MONGO_URI is not supplied.</summary>
    public int MongoPort { get; init; }

    /// <summary>Database name, for example "heritagetrail_semester_prod".</summary>
    public string Database { get; init; } = "";

    /// <summary>Folder for uploaded images, relative to the data root.</summary>
    public string Uploads { get; init; } = "";

    /// <summary>Folder for outgoing mail files, relative to the data root.</summary>
    public string MailOutbox { get; init; } = "";

    /// <summary>
    /// "None" never seeds, "Once" seeds an empty database, "Reset" drops the content and seeds again
    /// (never allowed in Production).
    /// </summary>
    public string SeedMode { get; init; } = "Once";

    /// <summary>Address of the public website; the admin console links to it and invitation mails point to it.</summary>
    public string PublicSiteUrl { get; init; } = "http://127.0.0.1:3200";

    /// <summary>Origins allowed to call the API with a signed-in member; exactly the public site's address.</summary>
    public string[] CorsOrigins { get; init; } = ["http://localhost:3200", "http://127.0.0.1:3200"];

    /// <summary>Where uploaded images are stored.</summary>
    public StorageConfig Storage { get; init; } = new();
}
