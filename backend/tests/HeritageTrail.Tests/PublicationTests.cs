using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class PublicationTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string Photo = "/images/sites/petra/img0.jpg";
    private const string Other = "/images/sites/petra/img1.jpg";
    private static string Key() => "publish-" + Guid.NewGuid().ToString("N");

    private static SiteInput Place() => new()
    {
        Name = "Market hall", Slug = Key(), Location = "York", CountryCode = "GB", Category = "Temples",
        HistoricalBackground = "Built in 1400", ArchitectureSignificance = "Stone arches",
        CulturalBackground = "A meeting point", ImagesCsv = Photo + ", " + Other, IsAssociated = true
    };
    private static EventInput Walk() => new()
    {
        Title = "Gate walk", Slug = Key(), Type = "walk", Venue = "West gate", Description = "Explore the city gates",
        ItineraryText = "Meet your guide", TimeZone = "Asia/Phnom_Penh",
        StartDate = "2030-04-10T07:00", EndDate = "2030-04-10T09:00"
    };

    [Theory]
    [InlineData("/images/sites/petra/not-in-the-catalogue.jpg")]
    [InlineData("/images/thumbs/sites/petra/img0.webp")]
    [InlineData("/videos/explainers/angkor-wat.webm")]
    [InlineData("https://example.test/stale.jpg")]
    public async Task SaveGallery_InvalidMedia_RejectsRequest(string url)
    {
        using var scope = _factory.Services.CreateScope();
        var gallery = scope.ServiceProvider.GetRequiredService<AdminGalleryService>();
        var caption = Key();
        try
        {
            var result = await gallery.AddAsync(caption, url, null, null, null);
            Assert.Equal(Outcome.Invalid, result.Outcome);
            Assert.False(await _db.Gallery.Find(g => g.Caption == caption).AnyAsync());
        }
        finally { await _db.Gallery.DeleteManyAsync(g => g.Caption == caption); }
    }

    [Fact]
    public async Task VerifyPoster_SeedEvents_ChecksOriginalsAndPreviews()
    {
        using var scope = _factory.Services.CreateScope();
        var media = scope.ServiceProvider.GetRequiredService<PublicationMedia>();
        var posters = await _db.Events.Find(x => x.PosterUrl != null).Project(x => x.PosterUrl!).ToListAsync();
        const string crop = "/images/events/mughal-marble-talk.jpg";
        Assert.Contains(crop, posters);
        foreach (var poster in posters) Assert.True(await media.AvailableAsync(poster, MediaUse.Poster), poster);
        Assert.False(await media.AvailableAsync(crop));
        Assert.False(await media.AvailableAsync("/images/thumbs/events/mughal-marble-talk.webp", MediaUse.Poster));
        try
        {
            foreach (var path in new[] { crop, "/images/thumbs/events/mughal-marble-talk.webp" })
            {
                _factory.Assets.UnavailableKey = "catalogue" + path;
                Assert.False(await media.AvailableAsync(crop, MediaUse.Poster));
                Assert.True(await media.AvailableAsync("/images/sites/taj-mahal/img2.jpg"));
            }
        }
        finally { _factory.Assets.UnavailableKey = null; }
    }

    [Theory]
    [InlineData("culture")]
    [InlineData("image")]
    [InlineData("film")]
    public async Task PublishSite_IncompleteFields_PreventsPublication(string missing)
    {
        using var scope = _factory.Services.CreateScope();
        var input = Place();
        if (missing == "culture") input.CulturalBackground = " ";
        if (missing == "image") input.ImagesCsv = "";
        if (missing == "film") input.Video = Photo;
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<AdminSitesService>().SaveAsync(input);
            Assert.Equal(Outcome.Invalid, result.Outcome);
            Assert.False(await _db.Sites.Find(x => x.Slug == input.Slug).AnyAsync());
        }
        finally { await _db.Sites.DeleteManyAsync(x => x.Slug == input.Slug); }
    }

    [Theory]
    [InlineData("description")]
    [InlineData("venue")]
    [InlineData("itinerary")]
    public async Task PublishEvent_IncompleteFields_PreventsPublication(string missing)
    {
        using var scope = _factory.Services.CreateScope();
        var input = Walk();
        if (missing == "description") input.Description = "";
        if (missing == "venue") input.Venue = " ";
        if (missing == "itinerary") input.ItineraryText = "\n ";
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<AdminEventsService>().SaveAsync(input);
            Assert.Equal(Outcome.Invalid, result.Outcome);
            Assert.False(await _db.Events.Find(x => x.Slug == input.Slug).AnyAsync());
        }
        finally { await _db.Events.DeleteManyAsync(x => x.Slug == input.Slug); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EditTitle_PublishedItem_ReservesOriginalSlug(bool place)
    {
        using var scope = _factory.Services.CreateScope();
        var sites = scope.ServiceProvider.GetRequiredService<AdminSitesService>();
        var events = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var input = Place();
        var walk = Walk();
        var slug = place ? input.Slug : walk.Slug;
        var changed = Key();
        try
        {
            Assert.Equal(Outcome.Success, (place ? await sites.SaveAsync(input) : await events.SaveAsync(walk)).Outcome);
            if (place)
            {
                var site = await _db.Sites.Find(x => x.Slug == slug).SingleAsync();
                input = SiteInput.FromSite(site);
                input.Name = "New title";
                Assert.Equal(Outcome.Success, (await sites.SaveAsync(input)).Outcome);
                input.Revision++;
                input.Slug = changed;
                Assert.Equal(Outcome.Invalid, (await sites.SaveAsync(input)).Outcome);
                Assert.Equal("New title", (await _db.Sites.Find(x => x.Slug == slug).SingleAsync()).Name);
                await sites.DeleteAsync(site.Id, input.Revision);
                input = Place();
                input.Slug = slug;
                Assert.Equal(Outcome.Invalid, (await sites.SaveAsync(input)).Outcome);
            }
            else
            {
                var ev = await _db.Events.Find(x => x.Slug == slug).SingleAsync();
                walk = EventInput.FromEvent(ev);
                walk.Title = "New title";
                Assert.Equal(Outcome.Success, (await events.SaveAsync(walk)).Outcome);
                walk.Revision++;
                walk.Slug = changed;
                Assert.Equal(Outcome.Invalid, (await events.SaveAsync(walk)).Outcome);
                Assert.Equal("New title", (await _db.Events.Find(x => x.Slug == slug).SingleAsync()).Title);
                await events.DeleteAsync(ev.Id, walk.Revision);
                walk = Walk();
                walk.Slug = slug;
                Assert.Equal(Outcome.Invalid, (await events.SaveAsync(walk)).Outcome);
            }
        }
        finally
        {
            await _db.Events.DeleteManyAsync(x => x.Slug == slug || x.Slug == changed);
            await _db.Sites.DeleteManyAsync(x => x.Slug == slug || x.Slug == changed);
        }
    }

    [Theory]
    [InlineData("06:44", true)]
    [InlineData("06:45", false)]
    [InlineData("06:59", false)]
    [InlineData("07:00", false)]
    public async Task SetInterest_MeetingTime_ClosesWithoutRemovingMembers(string now, bool eligible)
    {
        using var scope = _factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var walk = Walk();
        walk.MeetingTime = "06:45";
        var member = MongoDB.Bson.ObjectId.GenerateNewId().ToString();
        try
        {
            Assert.Equal(Outcome.Success, (await admin.SaveAsync(walk)).Outcome);
            var ev = await _db.Events.Find(e => e.Slug == walk.Slug).SingleAsync();
            Assert.Equal(new DateTime(2030, 4, 9, 23, 45, 0, DateTimeKind.Utc), ev.MeetingDate);
            Assert.Equal("06:45", EventInput.FromEvent(ev).MeetingTime);
            var clock = new FixedClock(DateTimeOffset.Parse($"2030-04-10T{now}:00+07:00"));
            var service = new EventsService(_db, clock);
            if (!eligible) await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = member });
            var stale = await service.SetInterest(ev.Slug, member, true, ev.StartDate, ev.StartDate, ev.AttendanceVersion);
            Assert.Equal(Outcome.Invalid, stale.Outcome);
            var result = await service.SetInterest(ev.Slug, member, eligible, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
            Assert.Equal(eligible ? Outcome.Success : Outcome.Invalid, result.Outcome);
            Assert.Single(await _db.Interests.Find(x => x.UserId == member).ToListAsync());
            if (!eligible)
            {
                var registration = await service.SetInterest(ev.Slug, MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
                    true, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
                Assert.Equal(Outcome.Invalid, registration.Outcome);
                Assert.Equal(1, await _db.Interests.CountDocumentsAsync(x => x.EventId == ev.Id));
            }
        }
        finally
        {
            await _db.Interests.DeleteManyAsync(x => x.UserId == member);
            await _db.Events.DeleteManyAsync(x => x.Slug == walk.Slug);
        }
    }

    private sealed class FixedClock(DateTimeOffset utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utc.ToUniversalTime();
    }

    [Theory]
    [InlineData("07:00", "Meet")]
    [InlineData("08:00", "Meet")]
    [InlineData("25:12", "Meet")]
    [InlineData("", "06:45 — Meet")]
    [InlineData("06:45", "06:40 — Meet")]
    [InlineData("06:45", "08:00 — Lecture\n07:15 — Meet")]
    public async Task PublishEvent_ConflictingArrival_RejectsSchedule(string meeting, string itinerary)
    {
        using var scope = _factory.Services.CreateScope();
        var walk = Walk();
        walk.MeetingTime = meeting;
        walk.ItineraryText = itinerary;
        var result = await scope.ServiceProvider.GetRequiredService<AdminEventsService>().SaveAsync(walk);
        Assert.Equal(Outcome.Invalid, result.Outcome);
        Assert.False(await _db.Events.Find(x => x.Slug == walk.Slug).AnyAsync());
    }

    [Fact]
    public async Task SaveSite_InvalidPhotoOrCover_PreservesPublishedRecord()
    {
        using var scope = _factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminSitesService>();
        var gallery = scope.ServiceProvider.GetRequiredService<AdminGalleryService>();
        var input = Place();
        input.CoverImage = Other;
        try
        {
            Assert.Equal(Outcome.Success, (await admin.SaveAsync(input)).Outcome);
            var site = await _db.Sites.Find(x => x.Slug == input.Slug).SingleAsync();
            Assert.Equal(Other, site.CoverImage);
            var url = "/api/v1/sites/" + site.Slug;
            var before = await _client.GetStringAsync(url);
            input = SiteInput.FromSite(site);
            input.Name = "Unpublished edit";
            _factory.Assets.UnavailableKey = "catalogue/images/thumbs/sites/petra/img0.webp";
            Assert.Equal(Outcome.Invalid, (await admin.SaveAsync(input)).Outcome);
            Assert.Equal(Outcome.Invalid, (await gallery.AddAsync("Missing preview", Photo, null, null, null)).Outcome);
            _factory.Assets.UnavailableKey = null;
            input.RemoveImages = [Photo, Other];
            Assert.Equal(Outcome.Invalid, (await admin.SaveAsync(input)).Outcome);
            input.RemoveImages.Clear();
            input.CoverImage = "/images/sites/petra/img2.jpg";
            Assert.Equal(Outcome.Invalid, (await admin.SaveAsync(input)).Outcome);
            Assert.Equal(before, await _client.GetStringAsync(url));
            input.CoverImage = Other;
            input.RemoveImages.Add(Other);
            Assert.Equal(Outcome.Success, (await admin.SaveAsync(input)).Outcome);
            Assert.Equal(Photo, (await _db.Sites.Find(x => x.Id == site.Id).SingleAsync()).CoverImage);
        }
        finally
        {
            _factory.Assets.UnavailableKey = null;
            await _db.Sites.DeleteManyAsync(x => x.Slug == input.Slug);
        }
    }
}
