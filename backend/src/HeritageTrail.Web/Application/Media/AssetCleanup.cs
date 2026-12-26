using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Media;

/// <summary>Store deletion work in MongoDB. Object storage is never called in a retried transaction.</summary>
public sealed class AssetCleanup(IHeritageTrailDb db, StorageConfig config, IAssetStore store, ILogger<AssetCleanup> logger)
{
    // Only files uploaded by staff may ever be deleted. The supplied catalogue is never touched.
    private bool Managed(string url) => config.UploadKey(url) is not null;

    /// <summary>
    /// Registers an upload before its file is written, so a file that is never used can be found and removed.
    /// </summary>
    public async Task<string> StageAsync(string key)
    {
        var url = StorageConfig.UploadRoot + key;
        if (!Managed(url)) throw new ArgumentException("Invalid generated upload key.", nameof(key));
        // Record before PUT. An abandoned upload is eligible for collection after the grace period.
        await db.AssetDeletions.InsertOneAsync(new AssetDeletion
        {
            Id = url, Staged = true, DueAt = DateTime.UtcNow.AddHours(1)
        });
        return url;
    }

    /// <summary>Marks an upload as used. It runs in the same transaction as the record that shows the picture.</summary>
    public async Task PublishAsync(IClientSessionHandle session, string url)
    {
        var result = await db.AssetDeletions.DeleteOneAsync(session, x => x.Id == url && x.Staged);
        if (result.DeletedCount != 1)
            throw new InvalidOperationException("The staged upload has expired. Upload the file again.");
    }

    // A file may be shared, so every place that can show it is checked.
    private async Task<bool> ReferencedAsync(IClientSessionHandle session, string url) =>
        await db.Gallery.Find(session, g => g.ImageUrl == url).AnyAsync() ||
        await db.Sites.Find(session, s => s.Images.Contains(url) || s.Video == url || s.ExplainerVideo == url).AnyAsync() ||
        await db.Events.Find(session, e => e.PosterUrl == url).AnyAsync() ||
        await db.AboutPages.Find(session, p => p.HeroImage == url || p.Content.Contains(url)).AnyAsync();

    // A pasted storage URL can share a live upload. It cannot resurrect a retired or staged key.
    public async Task<bool> CanAttachAsync(IClientSessionHandle session, string? url)
    {
        if (url is null) return true;
        if (Managed(url)) return await ReferencedAsync(session, url);
        if (url.StartsWith(StorageConfig.UploadRoot, StringComparison.Ordinal)) return false;
        return !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !new Uri(config.PublicBase + "/").IsBaseOf(uri);
    }

    /// <summary>Queues a replaced file for deletion, unless another record still shows it.</summary>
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

    /// <summary>Deletes the queued files. A failed deletion stays in the queue and is tried again.</summary>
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
    /// <summary>Empties the queue every ten seconds while the server runs.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do { await cleanup.DrainAsync(stoppingToken); }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
