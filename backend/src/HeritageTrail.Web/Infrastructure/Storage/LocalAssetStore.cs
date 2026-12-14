using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Infrastructure.Storage;

/// <summary>
/// Asset store that writes uploads to a folder on the server and serves them at /uploads.
/// </summary>
public sealed class LocalAssetStore : IAssetStore
{
    /// <summary>Address prefix of every file this store saves.</summary>
    public const string UrlPrefix = "/uploads/";

    private readonly string _dir;

    public LocalAssetStore(EnvironmentConfig config)
    {
        // Uploads live under the data root (outside the repository), in the folder of the current environment,
        // so a new build never deletes them.
        _dir = Path.Combine(WorkspacePaths.DataRoot, config.Uploads);
        Directory.CreateDirectory(_dir);
    }

    /// <inheritdoc />
    public async Task<string> SaveAsync(PreparedImage image)
    {
        await File.WriteAllBytesAsync(Path.Combine(_dir, image.Key), image.Bytes);
        return UrlPrefix + image.Key;
    }

    /// <inheritdoc />
    public Task DeleteAsync(string? url)
    {
        // Only files this store created are ever removed, and only by their file name: this refuses library
        // images and makes a crafted address such as "/uploads/../../appsettings.json" harmless.
        if (url is not null && url.StartsWith(UrlPrefix, StringComparison.Ordinal))
        {
            var path = Path.Combine(_dir, Path.GetFileName(url));
            if (File.Exists(path)) File.Delete(path);
        }
        return Task.CompletedTask;
    }
}
