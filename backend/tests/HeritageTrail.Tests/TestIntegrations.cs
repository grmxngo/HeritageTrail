using System.Collections.Concurrent;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;

namespace HeritageTrail.Tests;

internal sealed class TestAssetStore : IAssetStore
{
    public const string BaseUrl = "https://storage.example.test/images/";
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new();

    public int? WritesBeforeFailure { get; set; }

    public Task<string> SaveAsync(PreparedImage image)
    {
        if (WritesBeforeFailure == 0) throw new IOException("Interrupted upload");
        WritesBeforeFailure--;
        var url = BaseUrl + image.Key;
        Objects[url] = image.Bytes;
        return Task.FromResult(url);
    }

    public Task DeleteAsync(string? url)
    {
        if (url != null) Objects.TryRemove(url, out _);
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
