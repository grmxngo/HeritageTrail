using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Infrastructure.Storage;

/// <summary>Use authenticated bucket operations. Only a verified absence completes a cleanup job.</summary>
public sealed class S3AssetStore(IAmazonS3 client, StorageConfig config) : IAssetStore
{
    public async Task<bool> AvailableAsync(string key, string contentType)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var info = await client.GetObjectMetadataAsync(config.Bucket, key, timeout.Token);
        return info.HttpStatusCode == HttpStatusCode.OK && info.ContentLength > 0 &&
            string.Equals(info.Headers.ContentType?.Split(';')[0], contentType, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Stores a checked picture and returns its address.</summary>
    public async Task<string> SaveAsync(PreparedImage image)
    {
        using var stream = new MemoryStream(image.Bytes);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result = await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = config.Bucket, Key = image.Key, InputStream = stream, ContentType = "image/webp"
        }, timeout.Token);
        if (result.HttpStatusCode != HttpStatusCode.OK)
            throw new IOException("Storage did not confirm the upload.");
        return StorageConfig.UploadRoot + image.Key;
    }

    /// <summary>Deletes an uploaded file and confirms that it is gone.</summary>
    public async Task DeleteAsync(string? url)
    {
        if (url is null || config.UploadKey(url) is not { } key)
            throw new InvalidOperationException("Refusing to remove a key outside the managed uploads.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await client.DeleteObjectAsync(config.Bucket, key, timeout.Token);
        if (result.HttpStatusCode != HttpStatusCode.NoContent)
            throw new IOException("Storage did not acknowledge DELETE.");

        // A public 403, an unavailable bucket or a lost response is not proof of deletion.
        // Require a successful authenticated listing of the exact key prefix.
        var check = await client.ListObjectsV2Async(new ListObjectsV2Request
        {
            BucketName = config.Bucket, Prefix = key, MaxKeys = 1
        }, timeout.Token);
        if (check.HttpStatusCode != HttpStatusCode.OK || check.KeyCount != 0)
            throw new IOException("Storage did not confirm that the upload is absent.");
    }
}
