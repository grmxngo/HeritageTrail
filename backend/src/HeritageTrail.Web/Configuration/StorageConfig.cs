namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Uploaded-image storage. Provider "local" writes to a folder served at /uploads; provider "s3" puts the same
/// files into an S3-compatible bucket (MinIO, Amazon S3, …). Nothing else in the application changes.
/// </summary>
public sealed record StorageConfig
{
    public string Provider { get; init; } = "local";
    public string Endpoint { get; init; } = "";
    public string AccessKey { get; init; } = "";
    public string SecretKey { get; init; } = "";
    public string Bucket { get; init; } = "";

    /// <summary>Public base URL of the bucket, used to build the image address stored with the image.</summary>
    public string PublicBase { get; init; } = "";

    /// <summary>Require an HTTPS endpoint when enabled in the base configuration.</summary>
    public bool ForceSsl { get; init; }
}
