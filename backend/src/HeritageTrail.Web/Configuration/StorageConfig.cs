namespace HeritageTrail.Web.Configuration;

public sealed class StorageConfig
{
    public required string Endpoint { get; init; }
    public required bool ForceSsl { get; init; }
    public required string AccessKey { get; init; }
    public required string SecretKey { get; init; }
    public required string Bucket { get; init; }
    public required string PublicBase { get; init; }
}
