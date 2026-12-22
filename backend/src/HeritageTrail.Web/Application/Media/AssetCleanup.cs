using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Store deletion work in MongoDB. Object storage is never called in a retried transaction.</summary>
public sealed class AssetCleanup(IHeritageTrailDb db, StorageConfig config, IAssetStore store, ILogger<AssetCleanup> logger)
{
    private readonly string _prefix = config.PublicBase.TrimEnd('/') + "/";

    private bool Managed(string url) => url.StartsWith(_prefix, StringComparison.Ordinal) &&
        AssetRules.IsUploadKey(url[_prefix.Length..]);

    public async Task<string> StageAsync(string key)
    {
        var url = _prefix + key;
        if (!Managed(url)) throw new ArgumentException("Invalid generated upload key.", nameof(key));
        // Record before PUT. An abandoned upload is eligible for collection after the grace period.
        await db.AssetDeletions.InsertOneAsync(new AssetDeletion
        {
            Id = url, Staged = true, DueAt = DateTime.UtcNow.AddHours(1)
        });
        return url;
    }

    public async Task PublishAsync(IClientSessionHandle session, string url)
    {
        var result = await db.AssetDeletions.DeleteOneAsync(session, x => x.Id == url && x.Staged);
        if (result.DeletedCount != 1)
            throw new InvalidOperationException("The staged upload has expired. Upload the file again.");
    }

    private async Task<bool> ReferencedAsync(IClientSessionHandle session, string url) =>
        await db.Gallery.Find(session, g => g.ImageUrl == url).AnyAsync() ||
        await db.Sites.Find(session, s => s.Images.Contains(url) || s.Video == url || s.ExplainerVideo == url).AnyAsync() ||
        await db.Events.Find(session, e => e.PosterUrl == url).AnyAsync() ||
        await db.AboutPages.Find(session, p => p.HeroImage == url).AnyAsync();

    // A pasted storage URL can share a live upload. It cannot resurrect a retired or staged key.
    public async Task<bool> CanAttachAsync(IClientSessionHandle session, string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !new Uri(_prefix).IsBaseOf(uri)) return true;
        return Managed(url) && await ReferencedAsync(session, url);
    }

    public async Task RetireAsync(IClientSessionHandle session, string? url)
    {
        if (url is null || !Managed(url) ||
            await ReferencedAsync(session, url)) return;
        await db.AssetDeletions.InsertOneAsync(session, new AssetDeletion { Id = url, DueAt = DateTime.UtcNow });
    }

    // A definite form rejection can release its own upload early. An ambiguous commit must leave
    // the stage alone: either it was published atomically, or expiration will reclaim it.
    public async Task DiscardAsync(string? url)
    {
        if (url is null) return;
        await db.AssetDeletions.UpdateOneAsync(x => x.Id == url && x.Staged,
            Builders<AssetDeletion>.Update.Set(x => x.DueAt, DateTime.UtcNow));
        await DrainAsync();
    }

    public async Task DrainAsync(CancellationToken token = default)
    {
        try
        {
            for (var i = 0; i < 32 && !token.IsCancellationRequested; i++)
            {
                // Claim before I/O. If we die after DELETE, repeating it on a missing key is safe.
                var now = DateTime.UtcNow;
                var job = await db.AssetDeletions.FindOneAndUpdateAsync(x => x.DueAt <= now,
                    Builders<AssetDeletion>.Update.Set(x => x.Staged, false).Inc(x => x.Attempts, 1)
                        .Set(x => x.DueAt, now.AddSeconds(30)),
                    new FindOneAndUpdateOptions<AssetDeletion>
                    {
                        Sort = Builders<AssetDeletion>.Sort.Ascending(x => x.DueAt), ReturnDocument = ReturnDocument.After
                    }, token);
                if (job is null) return;
                try
                {
                    if (!Managed(job.Id))
                        throw new InvalidOperationException("Storage origin differs from queued upload. Check restore settings.");
                    await store.DeleteAsync(job.Id);
                    await db.AssetDeletions.DeleteOneAsync(x => x.Id == job.Id && x.Attempts == job.Attempts, token);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Media deletion attempt {Attempt} failed. The job remains queued.", job.Attempts);
                    // Do not make one staff request wait through an entire storage outage.
                    break;
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            // The editor's transaction has already committed. Never report that save as rejected.
            logger.LogWarning(ex, "Could not drain media deletions. Will retry.");
        }
    }
}

public sealed class AssetCleanupWorker(AssetCleanup cleanup) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do { await cleanup.DrainAsync(stoppingToken); }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
