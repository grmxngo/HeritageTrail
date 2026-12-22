using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>The rules staff meet when they schedule a programme. A refused form must not leave anything behind.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class ProgrammeRulesTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private static EventInput Walk() => new()
    {
        Title = "Gate walk", Slug = "rules-" + Guid.NewGuid().ToString("N"), Type = "walk", Venue = "West gate",
        Description = "Explore the city gates", ItineraryText = "Meet your guide", TimeZone = "Asia/Ho_Chi_Minh",
        StartDate = "2030-04-10T07:00", EndDate = "2030-04-10T09:00"
    };

    private async Task<(EditResult Result, Event? Saved)> SaveAsync(EventInput input)
    {
        using var scope = _factory.Services.CreateScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<AdminEventsService>().SaveAsync(input);
            return (result, await _db.Events.Find(e => e.Slug == input.Slug).FirstOrDefaultAsync());
        }
        finally { await _db.Events.DeleteManyAsync(e => e.Slug == input.Slug); }
    }

    private async Task AssertRefusedAsync(EventInput input, string field)
    {
        var (result, saved) = await SaveAsync(input);
        Assert.Equal((Outcome.Invalid, field), (result.Outcome, result.Field));
        Assert.NotEmpty(result.Message);
        Assert.Null(saved);
    }

    [Theory]
    [InlineData("Meet your guide")]
    [InlineData("07:00 — Meet")]
    [InlineData("7:00 — Meet")]
    [InlineData("07:00")]
    [InlineData("07:00 - Meet\n08:00 - Walk\n09:00 - End")]
    [InlineData("07:00 — Meet\nFree time\n08:30 — Return")]
    [InlineData("07:00 — Meet\n07:00 — Collect a map")]
    [InlineData("2030-04-10 07:00 — Meet")]
    [InlineData("07:00 – Meet at 5 Gate Street")]
    public async Task Itinerary_OrderedLocalTimes_IsPublished(string text)
    {
        var input = Walk();
        input.ItineraryText = text;
        var (result, saved) = await SaveAsync(input);
        Assert.True(result.Outcome == Outcome.Success, result.Message);
        Assert.Equal(text.Split('\n'), saved!.Itinerary);
        Assert.Equal(new DateTime(2030, 4, 10, 0, 0, 0, DateTimeKind.Utc), saved.StartDate);
    }

    [Theory]
    [InlineData("06:59 — Too early")]
    [InlineData("09:01 — After the end")]
    [InlineData("08:00 — Walk\n07:30 — Meet")]
    [InlineData("25:00 — Meet")]
    [InlineData("07:75 — Meet")]
    [InlineData("07:30 pm — Meet")]
    [InlineData("07:30 a.m. — Meet")]
    [InlineData("Meet at 07:30")]
    [InlineData("Step 1, 8:00 start")]
    [InlineData("2030-04-11 07:30 — Next day")]
    [InlineData("2030-04-09 07:30 — Day before")]
    [InlineData("2030-02-30 07:30 — No such day")]
    [InlineData("07:30x — Typing mistake")]
    [InlineData("")]
    [InlineData(" \n ")]
    [InlineData(null)]
    public async Task Itinerary_ConfusingTimes_IsRefused(string? text)
    {
        var input = Walk();
        input.ItineraryText = text;
        await AssertRefusedAsync(input, nameof(input.ItineraryText));
    }

    [Theory]
    [InlineData("2030-04-10 20:00 — Arrive\n2030-04-11 08:00 — Leave", true)]
    [InlineData("Settle in\n2030-04-11 08:00 — Leave", true)]
    [InlineData("20:00 — Which day?", false)]
    [InlineData("2030-04-11 08:00 — Leave\n2030-04-10 20:00 — Arrive", false)]
    [InlineData("2030-04-12 08:00 — Too late", false)]
    public async Task Itinerary_OvernightProgramme_NeedsADateOnEachTime(string text, bool valid)
    {
        var input = Walk();
        (input.StartDate, input.EndDate, input.ItineraryText) = ("2030-04-10T19:00", "2030-04-11T10:00", text);
        if (valid) Assert.Equal(Outcome.Success, (await SaveAsync(input)).Result.Outcome);
        else await AssertRefusedAsync(input, nameof(input.ItineraryText));
    }

    [Theory]
    [InlineData("06:45", true)]
    [InlineData("00:00", true)]
    [InlineData("06:59", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("07:00", false)]
    [InlineData("07:30", false)]
    [InlineData("6:45", false)]
    [InlineData("24:00", false)]
    [InlineData("06:60", false)]
    [InlineData("early", false)]
    [InlineData("06:45:00", false)]
    public async Task Arrival_MustBeBeforeTheStartOnTheSameDay(string? arrival, bool valid)
    {
        var input = Walk();
        input.MeetingTime = arrival;
        if (!valid)
        {
            await AssertRefusedAsync(input, nameof(input.MeetingTime));
            return;
        }
        var (result, saved) = await SaveAsync(input);
        Assert.Equal(Outcome.Success, result.Outcome);
        Assert.Equal(string.IsNullOrEmpty(arrival), saved!.MeetingDate is null);
        Assert.Equal(saved.MeetingDate ?? saved.StartDate, saved.RegistrationClosesAt);
        if (saved.MeetingDate is not null) Assert.Equal(arrival, EventInput.FromEvent(saved).MeetingTime);
    }

    // European clocks jump from 02:00 to 03:00 on 31 March 2030 (01:00 UTC) and repeat an hour on 27 October.
    [Theory]
    [InlineData("Europe/Rome", "2030-03-31T02:30", false)]
    [InlineData("Europe/Rome", "2030-03-31T03:00", true)]
    [InlineData("Europe/Rome", "2030-03-31T01:59", true)]
    [InlineData("Europe/Rome", "2030-10-27T02:30", false)]
    [InlineData("Europe/Rome", "2030-10-27T03:00", true)]
    [InlineData("Europe/Madrid", "2030-03-31T02:30", false)]
    [InlineData("Europe/Madrid", "2030-10-27T02:30", false)]
    [InlineData("Europe/London", "2030-03-31T01:30", false)]
    [InlineData("Europe/London", "2030-10-27T01:30", false)]
    [InlineData("Europe/London", "2030-10-27T02:30", true)]
    [InlineData("Europe/Athens", "2030-03-31T03:30", false)]
    [InlineData("Europe/Athens", "2030-10-27T03:30", false)]
    [InlineData("Asia/Tokyo", "2030-03-31T02:30", true)]
    [InlineData("Asia/Ho_Chi_Minh", "2030-10-27T02:30", true)]
    [InlineData("Asia/Kolkata", "2030-03-31T02:30", true)]
    [InlineData("Europe/Istanbul", "2030-03-31T03:30", true)]
    public async Task Start_ClockChangeNight_RefusesMissingAndRepeatedHours(string zone, string start, bool valid)
    {
        var input = Walk();
        (input.TimeZone, input.StartDate) = (zone, start);
        input.EndDate = start[..11] + "08:00";
        if (valid) Assert.Equal(start, EventInput.FromEvent((await SaveAsync(input)).Saved!).StartDate);
        else await AssertRefusedAsync(input, nameof(input.StartDate));
    }

    public static TheoryData<string, string?, string> SingleMistakes() => new()
    {
        { nameof(EventInput.Type), "seminar", nameof(EventInput.Type) },
        { nameof(EventInput.Type), "", nameof(EventInput.Type) },
        { nameof(EventInput.TimeZone), "Mars/Olympus_Mons", nameof(EventInput.TimeZone) },
        { nameof(EventInput.TimeZone), "Hanoi", nameof(EventInput.TimeZone) },
        { nameof(EventInput.StartDate), "10/04/2030", nameof(EventInput.StartDate) },
        { nameof(EventInput.StartDate), "", nameof(EventInput.StartDate) },
        { nameof(EventInput.EndDate), "later", nameof(EventInput.EndDate) },
        { nameof(EventInput.EndDate), "2030-04-10T07:00", nameof(EventInput.EndDate) },
        { nameof(EventInput.EndDate), "2030-04-09T09:00", nameof(EventInput.EndDate) },
        { nameof(EventInput.SiteId), "petra", nameof(EventInput.SiteId) },
        { nameof(EventInput.SiteId), "0123456789abcdef01234567", nameof(EventInput.SiteId) },
        { nameof(EventInput.Description), " ", nameof(EventInput.Description) },
        { nameof(EventInput.Venue), null, nameof(EventInput.Venue) },
        { nameof(EventInput.PosterUrl), "javascript:alert(1)", nameof(EventInput.PosterUrl) },
        { nameof(EventInput.PosterUrl), "https://example.test/a.jpg", nameof(EventInput.PosterUrl) },
        { nameof(EventInput.PosterUrl), "/videos/explainers/petra.webm", nameof(EventInput.PosterUrl) },
        { nameof(EventInput.PosterUrl), "/images/events/none.jpg", nameof(EventInput.PosterUrl) }
    };

    [Theory]
    [MemberData(nameof(SingleMistakes))]
    public async Task Programme_OneMistake_PointsToThatField(string property, string? value, string field)
    {
        var input = Walk();
        typeof(EventInput).GetProperty(property)!.SetValue(input, value);
        await AssertRefusedAsync(input, field);
    }

    [Theory]
    [InlineData("not-an-id")]
    [InlineData("0123456789abcdef01234567")]
    public async Task Edit_UnknownProgramme_IsMissingAndNotRecreated(string id)
    {
        var input = Walk();
        (input.Id, input.Revision) = (id, 0);
        var (result, saved) = await SaveAsync(input);
        Assert.Equal(Outcome.Missing, result.Outcome);
        Assert.Null(saved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(99L)]
    public async Task Delete_OutdatedRevision_KeepsTheProgramme(long? revision)
    {
        var walk = new Event { Slug = "rules-" + Guid.NewGuid().ToString("N"), Title = "Walk", Revision = 3 };
        await _db.Events.InsertOneAsync(walk);
        try
        {
            using var scope = _factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
            Assert.Equal(Outcome.Invalid, (await service.DeleteAsync(walk.Id, revision)).Outcome);
            Assert.True(await _db.Events.Find(e => e.Id == walk.Id).AnyAsync());
            Assert.Equal(Outcome.Success, (await service.DeleteAsync(walk.Id, 3)).Outcome);
        }
        finally { await _db.Events.DeleteManyAsync(e => e.Id == walk.Id); }
    }
}
