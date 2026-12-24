using System.Text.RegularExpressions;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Hosting;

// Preserve existing URLs and stream public S3 objects without forwarding cookies or credentials.
internal static class CatalogueMedia
{
    /// <summary>Sends one picture or film from storage. Any path outside the known folders is a 404.</summary>
    public static async Task ServeAsync(HttpContext context, IHttpClientFactory clients, CancellationToken abort)
    {
        var request = context.Request;
        var response = context.Response;
        var path = request.Path.Value!;
        var upload = path.StartsWith(StorageConfig.UploadRoot, StringComparison.Ordinal);
        var key = upload ? path[StorageConfig.UploadRoot.Length..] : path.TrimStart('/');
        if (upload ? !AssetRules.IsUploadKey(key) : !Regex.IsMatch(key, @"\A(images|videos)/([a-z0-9-]+/)*[a-z0-9-]+\.(jpg|webp|webm)\z"))
        {
            response.StatusCode = 404;
            return;
        }

        using var client = clients.CreateClient("catalogue");
        using var read = new HttpRequestMessage(new HttpMethod(request.Method), upload ? key : "catalogue/" + key);
        foreach (var name in new[] { "Range", "If-None-Match", "If-Modified-Since" })
            if (request.Headers.TryGetValue(name, out var value))
                read.Headers.TryAddWithoutValidation(name, value.ToString());

        using var result = await client.SendAsync(read, HttpCompletionOption.ResponseHeadersRead, abort);
        response.StatusCode = (int)result.StatusCode;
        if (!result.IsSuccessStatusCode && response.StatusCode != 304)
        {
            if (response.StatusCode == 403) response.StatusCode = 404;
            if (result.Content.Headers.ContentRange is { } range) response.Headers.ContentRange = range.ToString();
            return;
        }

        response.Headers.CacheControl = upload ? "no-cache" : "public, max-age=86400";
        response.Headers.AcceptRanges = "bytes";
        if (result.Headers.ETag is { } tag) response.Headers.ETag = tag.ToString();
        if (result.Content.Headers.LastModified is { } modified) response.Headers.LastModified = modified.ToString("R");
        if (response.StatusCode == 304) return;
        response.ContentType = result.Content.Headers.ContentType?.MediaType;
        response.ContentLength = result.Content.Headers.ContentLength;
        if (result.Content.Headers.ContentRange is { } partial) response.Headers.ContentRange = partial.ToString();
        if (!HttpMethods.IsHead(request.Method))
            await result.Content.CopyToAsync(response.Body, abort);
    }
}
