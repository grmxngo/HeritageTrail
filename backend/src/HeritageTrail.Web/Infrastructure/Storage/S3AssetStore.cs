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
    private readonly string _prefix = config.PublicBase.TrimEnd('/') + "/";

    public async Task<bool> VerifyAsync(string key, string contentType, string? expectedHash)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var obj = await client.GetObjectAsync(config.Bucket, key, timeout.Token);
        if (obj.HttpStatusCode != HttpStatusCode.OK || obj.ContentLength <= 0 ||
            !string.Equals(obj.Headers.ContentType?.Split(';')[0], contentType, StringComparison.OrdinalIgnoreCase))
            return false;
        if (expectedHash is not null)
        {
            var digest = await System.Security.Cryptography.SHA256.HashDataAsync(obj.ResponseStream, timeout.Token);
            return Convert.ToHexString(digest).Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
        }
        // Older managed uploads have no manifest. Decode the stored WebP instead of trusting its extension.
        if (!AssetRules.IsUploadKey(key) || obj.ContentLength > 32 * 1024 * 1024) return false;
        using var bytes = new MemoryStream();
        await obj.ResponseStream.CopyToAsync(bytes, timeout.Token);
        bytes.Position = 0;
        using var codec = SkiaSharp.SKCodec.Create(bytes);
        if (codec is null || codec.EncodedFormat != SkiaSharp.SKEncodedImageFormat.Webp ||
            (long)codec.Info.Width * codec.Info.Height > 24_000_000) return false;
        using var bitmap = new SkiaSharp.SKBitmap(codec.Info);
        return codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SkiaSharp.SKCodecResult.Success;
    }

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
        return _prefix + image.Key;
    }

    public async Task DeleteAsync(string? url)
    {
        if (url is null || !url.StartsWith(_prefix, StringComparison.Ordinal) ||
            !AssetRules.IsUploadKey(url[_prefix.Length..]))
            throw new InvalidOperationException("Refusing to remove a key outside the managed uploads.");
        var key = url[_prefix.Length..];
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
