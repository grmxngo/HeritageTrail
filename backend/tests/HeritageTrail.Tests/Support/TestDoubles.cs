using System.Collections.Concurrent;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;

namespace HeritageTrail.Tests;

internal sealed class TestAssetStore : IAssetStore
{
    public const string UploadRoot = "/images/uploads/";
    public const string BaseUrl = "https://storage.example.test/images/";
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new();

    public string? UnavailableKey { get; set; }
    public Task<bool> VerifyAsync(string key, string contentType, string? expectedHash)
    {
        if (key == UnavailableKey) return Task.FromResult(false);
        if (key.StartsWith("catalogue/", StringComparison.Ordinal)) return Task.FromResult(expectedHash?.Length == 64);
        return Task.FromResult((Objects.TryGetValue(UploadRoot + key, out var bytes) || Objects.TryGetValue(BaseUrl + key, out bytes)) &&
            (expectedHash is null || Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) == expectedHash));
    }

    public string? FailBeforeDelete { get; set; }
    public string? FailAfterDelete { get; set; }
    public int? WritesBeforeFailure { get; set; }

    public Task<string> SaveAsync(PreparedImage image)
    {
        if (WritesBeforeFailure == 0) throw new IOException("Interrupted upload");
        WritesBeforeFailure--;
        var url = UploadRoot + image.Key;
        Objects[url] = image.Bytes;
        return Task.FromResult(url);
    }

    public Task DeleteAsync(string? url)
    {
        if (url is null) return Task.CompletedTask;
        if (url == FailBeforeDelete) throw new IOException("Object storage offline");
        Objects.TryRemove(url, out _);
        if (url == FailAfterDelete) throw new IOException("DELETE acknowledgement lost");
        return Task.CompletedTask;
    }
}

internal sealed class TestEmailSender : IEmailSender
{
    public ConcurrentQueue<(string To, string Subject, string Body)> Messages { get; } = new();

    public Task<string> SendAsync(string to, string subject, string body)
    {
        Messages.Enqueue((to, subject, body));
        return Task.FromResult(DomainContracts.MailAccepted);
    }
}
