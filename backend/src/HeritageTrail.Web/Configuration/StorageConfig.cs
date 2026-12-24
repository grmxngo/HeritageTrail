namespace HeritageTrail.Web.Configuration;

public sealed class StorageConfig
{
    public required string Endpoint { get; init; }
    public required bool ForceSsl { get; init; }
    public required string AccessKey { get; init; }
    public required string SecretKey { get; init; }
    public required string Bucket { get; init; }
    public required string PublicBase { get; init; }

    // Existing records and queued deletions can still use the configured absolute URL.
    public const string UploadRoot = "/images/uploads/";

    /// <summary>The storage key of a file uploaded by staff, or null for any other address.</summary>
    public string? UploadKey(string url)
    {
        var prefix = url.StartsWith(UploadRoot, StringComparison.Ordinal) ? UploadRoot : PublicBase + "/";
        if (!url.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var key = url[prefix.Length..];
        return Application.Media.AssetRules.IsUploadKey(key) ? key : null;
    }
}
