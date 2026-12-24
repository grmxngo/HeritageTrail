using System.Net;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Storage;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>The S3 adapter against a scripted client: success is reported only when storage has confirmed it.</summary>
public sealed class ObjectStorageTests
{
    private const string Key = "0123456789abcdef0123456789abcdef.webp";

    private sealed class ScriptedS3() : AmazonS3Client("test", "test", new AmazonS3Config { ServiceURL = "http://storage.invalid" })
    {
        public byte[] Body = [];
        public string Type = "image/webp";
        public HttpStatusCode Status = HttpStatusCode.OK;
        public int Remaining;
        public List<string> Calls { get; } = [];

        public override Task<GetObjectResponse> GetObjectAsync(string bucket, string key, CancellationToken token = default)
        {
            Calls.Add($"GET {bucket}/{key}");
            var response = new GetObjectResponse { HttpStatusCode = Status, ResponseStream = new MemoryStream(Body), ContentLength = Body.Length };
            response.Headers.ContentType = Type;
            return Task.FromResult(response);
        }

        public override Task<PutObjectResponse> PutObjectAsync(PutObjectRequest request, CancellationToken token = default)
        {
            Calls.Add($"PUT {request.BucketName}/{request.Key} {request.ContentType}");
            return Task.FromResult(new PutObjectResponse { HttpStatusCode = Status });
        }

        public override Task<DeleteObjectResponse> DeleteObjectAsync(string bucket, string key, CancellationToken token = default)
        {
            Calls.Add($"DELETE {bucket}/{key}");
            return Task.FromResult(new DeleteObjectResponse { HttpStatusCode = Status });
        }

        public override Task<ListObjectsV2Response> ListObjectsV2Async(ListObjectsV2Request request, CancellationToken token = default)
        {
            Calls.Add($"LIST {request.Prefix}");
            return Task.FromResult(new ListObjectsV2Response { HttpStatusCode = HttpStatusCode.OK, KeyCount = Remaining });
        }
    }

    private static S3AssetStore Store(IAmazonS3 client) => new(client, new StorageConfig
    {
        Endpoint = "storage.invalid", ForceSsl = false, AccessKey = "test", SecretKey = "test", Bucket = "images",
        PublicBase = "https://media.example.test/images"
    });

    private static byte[] Picture(SKEncodedImageFormat format, int width = 640, int height = 400)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.White);
        bitmap.SetPixel(0, 0, SKColors.Black);
        using var data = bitmap.Encode(format, 100);
        return data.ToArray();
    }

    [Theory]
    [InlineData("image/jpeg", HttpStatusCode.OK, true, true)]
    [InlineData("image/jpeg; charset=binary", HttpStatusCode.OK, true, true)]
    [InlineData("IMAGE/JPEG", HttpStatusCode.OK, true, true)]
    [InlineData("text/html", HttpStatusCode.OK, true, false)]
    [InlineData("image/jpeg", HttpStatusCode.OK, false, false)]
    [InlineData("image/jpeg", HttpStatusCode.NoContent, true, false)]
    public async Task CatalogueFile_TypeAndHash_MustBothMatch(string type, HttpStatusCode status, bool sameBytes, bool valid)
    {
        using var client = new ScriptedS3 { Body = [1, 2, 3], Type = type, Status = status };
        var hash = Convert.ToHexString(SHA256.HashData(sameBytes ? client.Body : [9]));
        Assert.Equal(valid, await Store(client).VerifyAsync("catalogue/a.jpg", "image/jpeg", hash));
        Assert.Equal("GET images/catalogue/a.jpg", client.Calls.Single());
    }

    [Fact]
    public async Task EmptyFile_IsNeverValid()
    {
        using var client = new ScriptedS3();
        Assert.False(await Store(client).VerifyAsync(Key, "image/webp", null));
    }

    [Theory]
    [InlineData("webp", true)]
    [InlineData("png", false)]
    [InlineData("truncated", false)]
    [InlineData("text", false)]
    public async Task OldUpload_WithoutAHash_IsDecodedBeforeUse(string content, bool valid)
    {
        var webp = Picture(SKEncodedImageFormat.Webp, 200, 200);
        using var client = new ScriptedS3
        {
            Body = content switch
            {
                "webp" => webp, "png" => Picture(SKEncodedImageFormat.Png), "truncated" => webp[..20], _ => "<html>"u8.ToArray()
            }
        };
        Assert.Equal(valid, await Store(client).VerifyAsync(Key, "image/webp", null));
        Assert.False(await Store(client).VerifyAsync("other.webp", "image/webp", null));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.Accepted, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public async Task Save_ReturnsAnAddressOnlyAfterConfirmation(HttpStatusCode status, bool confirmed)
    {
        using var client = new ScriptedS3 { Status = status };
        var save = () => Store(client).SaveAsync(new PreparedImage(Key, [1]));
        if (confirmed) Assert.Equal("/images/uploads/" + Key, await save());
        else await Assert.ThrowsAsync<IOException>(save);
        Assert.Equal($"PUT images/{Key} image/webp", client.Calls.Single());
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, 0, true)]
    [InlineData(HttpStatusCode.NoContent, 1, false)]
    [InlineData(HttpStatusCode.Forbidden, 0, false)]
    public async Task Delete_IsDoneOnlyWhenTheFileIsGone(HttpStatusCode status, int remaining, bool confirmed)
    {
        using var client = new ScriptedS3 { Status = status, Remaining = remaining };
        var delete = () => Store(client).DeleteAsync("/images/uploads/" + Key);
        if (confirmed) await delete();
        else await Assert.ThrowsAsync<IOException>(delete);
        Assert.Equal("DELETE images/" + Key, client.Calls[0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/images/sites/petra/img0.jpg")]
    [InlineData("https://other.example/" + Key)]
    public async Task Delete_FileOutsideManagedUploads_IsNeverSentToStorage(string? url)
    {
        using var client = new ScriptedS3();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store(client).DeleteAsync(url));
        Assert.Empty(client.Calls);
    }

    /// <summary>Adds the orientation a phone writes into a JPEG.</summary>
    private static byte[] WithOrientation(byte[] jpeg, byte value)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, .. "MM"u8, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x01, 0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, value, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        ];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    // The dark corner starts top left in the stored file. EXIF 1-8 says where a viewer must show it.
    [Theory]
    [InlineData(1, false, false, false)]
    [InlineData(2, false, true, false)]
    [InlineData(3, false, true, true)]
    [InlineData(4, false, false, true)]
    [InlineData(5, true, false, false)]
    [InlineData(6, true, true, false)]
    [InlineData(7, true, true, true)]
    [InlineData(8, true, false, true)]
    public async Task PhonePhoto_Orientation_IsAppliedOnce(byte orientation, bool turned, bool right, bool bottom)
    {
        using var source = new SKBitmap(640, 400);
        source.Erase(SKColors.White);
        using (var canvas = new SKCanvas(source)) canvas.DrawRect(0, 0, 160, 160, new SKPaint { Color = SKColors.Black });
        using var encoded = source.Encode(SKEncodedImageFormat.Jpeg, 100);
        var bytes = WithOrientation(encoded.ToArray(), orientation);
        var (image, error) = await AssetRules.PrepareAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "phone.JPG"));
        Assert.Null(error);
        using var result = SKBitmap.Decode(image!.Bytes);
        Assert.Equal(turned ? (400, 640) : (640, 400), (result.Width, result.Height));
        foreach (var (x, y) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var dark = result.GetPixel(x ? result.Width - 4 : 4, y ? result.Height - 4 : 4).Red < 128;
            Assert.Equal((x, y) == (right, bottom), dark);
        }
    }

    [Theory]
    [InlineData("photo.gif")]
    [InlineData("photo.svg")]
    [InlineData("photo.jpg.exe")]
    [InlineData("photo")]
    [InlineData(".jpg.html")]
    public async Task Upload_OtherFileType_IsRefusedByName(string name)
    {
        var bytes = Picture(SKEncodedImageFormat.Png);
        var (image, error) = await AssetRules.PrepareAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", name));
        Assert.Null(image);
        Assert.Equal("Only jpg, png and webp images are allowed.", error);
    }
}
