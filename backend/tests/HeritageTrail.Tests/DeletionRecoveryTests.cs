using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models.Forms;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class DeletionRecoveryTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Theory]
    [InlineData("site", "gallery")]
    [InlineData("event", "gallery")]
    [InlineData("site", "assetDeletions")]
    [InlineData("event", "assetDeletions")]
    public async Task Delete_LaterWriteRejected_RollsBackAllChanges(string kind, string failAt)
    {
        var slug = "interrupt-" + Guid.NewGuid().ToString("N");
        var url = TestAssetStore.BaseUrl + Guid.NewGuid().ToString("N") + ".webp";
        var site = new HeritageSite { Slug = slug, Images = [url] };
        var ev = new Event { Slug = slug, PosterUrl = url };
        var id = kind == "site" ? site.Id : ev.Id;
        var gallery = new GalleryItem { RefType = kind, RefId = id, Caption = slug };
        var user = ObjectId.GenerateNewId().ToString();
        using var scope = _factory.Services.CreateScope();
        async Task Delete()
        {
            if (kind == "site") await scope.ServiceProvider.GetRequiredService<AdminSitesService>().DeleteAsync(id, 0);
            else await scope.ServiceProvider.GetRequiredService<AdminEventsService>().DeleteAsync(id, 0);
        }
        Task<BsonDocument> Validator(BsonDocument rule) => _db.Gallery.Database.RunCommandAsync<BsonDocument>(
            new BsonDocument { { "collMod", failAt }, { "validator", rule } });
        try
        {
            _factory.Assets.Objects[url] = PixelPng;
            if (kind == "site")
            {
                await _db.Sites.InsertOneAsync(site);
                await _db.Invitations.InsertOneAsync(new Invitation { SiteId = id, FromUserId = user });
            }
            else
            {
                await _db.Events.InsertOneAsync(ev);
                await _db.Interests.InsertOneAsync(new EventInterest { EventId = id, UserId = user });
            }
            await _db.Gallery.InsertOneAsync(gallery);
            // The cleanup job is the last write, after both the gallery and member records changed.
            BsonValue blocked = failAt == "gallery" ? new BsonObjectId(ObjectId.Parse(gallery.Id)) : new BsonString(url);
            await Validator(new BsonDocument("_id", new BsonDocument("$ne", blocked)));
            var failure = await Assert.ThrowsAnyAsync<MongoException>(Delete);
            Assert.Contains("validation", failure.Message, StringComparison.OrdinalIgnoreCase);
            Assert.True(kind == "site" ? await _db.Sites.Find(s => s.Id == id).AnyAsync()
                : await _db.Events.Find(e => e.Id == id).AnyAsync());
            Assert.Equal(id, (await _db.Gallery.Find(g => g.Id == gallery.Id).SingleAsync()).RefId);
            Assert.True(kind == "site" ? await _db.Invitations.Find(i => i.SiteId == id).AnyAsync()
                : await _db.Interests.Find(i => i.EventId == id).AnyAsync());
            Assert.True(_factory.Assets.Objects.ContainsKey(url));
            Assert.False(await _db.AssetDeletions.Find(x => x.Id == url).AnyAsync());

            await Validator(new BsonDocument());
            await Delete();
            await Delete(); // A repeated request has no further effects.
            Assert.False(await _db.Sites.Find(s => s.Id == id).AnyAsync());
            Assert.False(await _db.Events.Find(e => e.Id == id).AnyAsync());
            Assert.Null((await _db.Gallery.Find(g => g.Id == gallery.Id).SingleAsync()).RefId);
            Assert.False(await _db.Invitations.Find(i => i.SiteId == id).AnyAsync());
            Assert.False(await _db.Interests.Find(i => i.EventId == id).AnyAsync());
            Assert.False(_factory.Assets.Objects.ContainsKey(url));
        }
        finally
        {
            await Validator(new BsonDocument());
            await _db.Gallery.DeleteOneAsync(g => g.Id == gallery.Id);
            await _db.Sites.DeleteOneAsync(s => s.Id == id);
            await _db.Events.DeleteOneAsync(e => e.Id == id);
            await _db.Invitations.DeleteManyAsync(i => i.SiteId == id);
            await _db.Interests.DeleteManyAsync(i => i.EventId == id);
            await _factory.Assets.DeleteAsync(url);
        }
    }

    [Theory]
    [InlineData(false, TestAssetStore.BaseUrl)]
    [InlineData(true, TestAssetStore.BaseUrl)]
    [InlineData(false, TestAssetStore.UploadRoot)]
    [InlineData(true, TestAssetStore.UploadRoot)]
    public async Task DeleteObject_LostResponse_AllowsRetry(bool lostReply, string prefix)
    {
        var url = prefix + Guid.NewGuid().ToString("N") + ".webp";
        var ev = new Event { Slug = Guid.NewGuid().ToString("N"), PosterUrl = url };
        var store = _factory.Assets;
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var cleanup = services.GetRequiredService<AssetCleanup>();
        try
        {
            await _db.Events.InsertOneAsync(ev);
            store.Objects[url] = PixelPng;
            if (lostReply) store.FailAfterDelete = url;
            else store.FailBeforeDelete = url;
            var result = await services.GetRequiredService<AdminEventsService>().DeleteAsync(ev.Id, 0);
            Assert.Equal(Outcome.Success, result.Outcome);
            Assert.False(await _db.Events.Find(e => e.Id == ev.Id).AnyAsync());
            var job = await _db.AssetDeletions.Find(x => x.Id == url).SingleAsync();
            Assert.False(job.Staged);
            Assert.Equal(1, job.Attempts);
            await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
            Assert.Contains("awaiting removal from storage", await _client.GetStringAsync("/admin"));
            Assert.Equal(!lostReply, store.Objects.ContainsKey(url));
            var pasted = await services.GetRequiredService<AdminGalleryService>().AddAsync("Retired", url, null, null, null);
            Assert.Equal(Outcome.Invalid, pasted.Outcome);
            store.FailAfterDelete = store.FailBeforeDelete = null;
            await _db.AssetDeletions.UpdateOneAsync(x => x.Id == url,
                Builders<AssetDeletion>.Update.Set(x => x.DueAt, DateTime.UnixEpoch));
            await cleanup.DrainAsync();
            await cleanup.DrainAsync();
            Assert.False(await _db.AssetDeletions.Find(x => x.Id == url).AnyAsync());
            Assert.False(store.Objects.ContainsKey(url));
            Assert.DoesNotContain("awaiting removal from storage", await _client.GetStringAsync("/admin"));
        }
        finally
        {
            store.FailAfterDelete = store.FailBeforeDelete = null;
            await _db.AssetDeletions.DeleteOneAsync(x => x.Id == url);
            await _db.Events.DeleteOneAsync(e => e.Id == ev.Id);
            await _db.Gallery.DeleteManyAsync(x => x.ImageUrl == url);
            await store.DeleteAsync(url);
        }
    }

    [Fact]
    public async Task Cleanup_ExpiredUpload_BlocksLatePublication()
    {
        var cleanup = _factory.Services.GetRequiredService<AssetCleanup>();
        var url = await cleanup.StageAsync(Guid.NewGuid().ToString("N") + ".webp");
        _factory.Assets.Objects[url] = PixelPng;
        await cleanup.DrainAsync();
        Assert.True(_factory.Assets.Objects.ContainsKey(url));
        await _db.AssetDeletions.UpdateOneAsync(x => x.Id == url,
            Builders<AssetDeletion>.Update.Set(x => x.DueAt, DateTime.UnixEpoch));
        await cleanup.DrainAsync();
        Assert.False(_factory.Assets.Objects.ContainsKey(url));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _db.CatalogueWriteAsync(async s =>
        {
            await cleanup.PublishAsync(s, url);
            return true;
        }));
    }

    [Fact]
    public async Task Delete_ConcurrentInterestOrGalleryLink_LeavesNoReferences()
    {
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var admin = services.GetRequiredService<AdminEventsService>();
        var gallery = services.GetRequiredService<AdminGalleryService>();
        var member = services.GetRequiredService<EventsService>();
        for (int i = 0; i < 5; i++)
        {
            var ev = new Event { Slug = "race-" + Guid.NewGuid().ToString("N"), StartDate = DateTime.UtcNow.Date.AddDays(1) };
            await _db.Events.InsertOneAsync(ev);
            var link = gallery.AddAsync(ev.Slug, "/images/sites/petra/img0.jpg", "event", "event:" + ev.Id, null);
            var save = member.SetInterest(ev.Slug, ObjectId.GenerateNewId().ToString(), true, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
            var remove = admin.DeleteAsync(ev.Id, 0);
            await Task.WhenAll(link, save, remove);
            // A registration that wins the race must survive the old delete request.
            if ((await save).Outcome == Outcome.Success)
            {
                Assert.NotEqual(Outcome.Success, (await remove).Outcome);
                Assert.True(await _db.Interests.Find(x => x.EventId == ev.Id).AnyAsync());
                var current = await admin.FindAsync(ev.Id);
                Assert.NotNull(current);
                Assert.Equal(Outcome.Success, (await admin.DeleteAsync(ev.Id, current.Revision)).Outcome);
            }
            else Assert.Equal(Outcome.Success, (await remove).Outcome);
            Assert.Contains((await save).Outcome, new[] { Outcome.Success, Outcome.Missing });
            Assert.Contains((await link).Outcome, new[] { Outcome.Success, Outcome.Invalid });
            Assert.False(await _db.Interests.Find(x => x.EventId == ev.Id).AnyAsync());
            Assert.False(await _db.Gallery.Find(x => x.RefId == ev.Id).AnyAsync());
            await _db.Gallery.DeleteManyAsync(x => x.Caption == ev.Slug);
        }
    }

    [Fact]
    public async Task DeleteSite_ConcurrentEventCreation_PreventsDanglingVenue()
    {
        using var scope = _factory.Services.CreateScope();
        var sites = scope.ServiceProvider.GetRequiredService<AdminSitesService>();
        var events = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var site = new HeritageSite { Slug = "venue-" + Guid.NewGuid().ToString("N") };
        await _db.Sites.InsertOneAsync(site);
        try
        {
            var programme = new EventInput
            {
                Venue = "Gate", ItineraryText = "Meet at the gate", Description = "Walk",
                SiteId = site.Id, Type = "walk", Slug = site.Slug, Title = site.Slug, TimeZone = "UTC",
                StartDate = "2030-03-02T11:00", EndDate = "2030-03-02T12:00"
            };
            var save = events.SaveAsync(programme);
            var remove = sites.DeleteAsync(site.Id, 0);
            await Task.WhenAll(save, remove);
            var exists = await _db.Sites.Find(x => x.Id == site.Id).AnyAsync();
            Assert.Equal(exists, await _db.Events.Find(x => x.SiteId == site.Id).AnyAsync());
            Assert.Equal(exists, (await save).Outcome == Outcome.Success);
            Assert.NotEqual(exists, (await remove).Result.Outcome == Outcome.Success);
        }
        finally
        {
            await _db.Events.DeleteManyAsync(e => e.SiteId == site.Id);
            await _db.Sites.DeleteOneAsync(s => s.Id == site.Id);
        }
    }

    [Fact]
    public async Task DeleteEvent_SharedPoster_PreservesGalleryImage()
    {
        using var scope = _factory.Services.CreateScope();
        var gallery = scope.ServiceProvider.GetRequiredService<AdminGalleryService>();
        var events = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        for (var i = 0; i < 5; i++)
        {
            var url = TestAssetStore.BaseUrl + Guid.NewGuid().ToString("N") + ".webp";
            var ev = new Event { Slug = Guid.NewGuid().ToString("N"), PosterUrl = url };
            _factory.Assets.Objects[url] = PixelPng;
            await _db.Events.InsertOneAsync(ev);
            var remove = events.DeleteAsync(ev.Id, 0);
            var share = gallery.AddAsync(ev.Slug, url, null, null, null);
            await Task.WhenAll(remove, share);
            Assert.Equal(Outcome.Success, (await remove).Outcome);
            var image = await _db.Gallery.Find(x => x.ImageUrl == url).SingleOrDefaultAsync();
            Assert.Equal(image is not null, (await share).Outcome == Outcome.Success);
            Assert.Equal(image is not null, _factory.Assets.Objects.ContainsKey(url));
            if (image is not null) await gallery.DeleteAsync(image.Id);
            Assert.False(_factory.Assets.Objects.ContainsKey(url));
        }
    }
}
