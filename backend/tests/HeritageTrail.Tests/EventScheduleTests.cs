using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;
using Xunit.Abstractions;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class EventScheduleTests(TestAppFactory factory, ITestOutputHelper log) : IntegrationTest(factory)
{
    private static EventInput Walk() => new()
    {
        Title = "Gate walk", Slug = "gate-" + Guid.NewGuid().ToString("N"), Type = "walk",
        Venue = "West gate", Description = "Explore the city gates",
        ItineraryText = "06:45 - Gather at the west gate", TimeZone = "Asia/Phnom_Penh",
        MeetingTime = "06:45", StartDate = "2030-04-10T07:00", EndDate = "2030-04-10T09:00"
    };

    private async Task<Event> Publish(AdminEventsService staff)
    {
        var form = Walk();
        Assert.Equal(Outcome.Success, (await staff.SaveAsync(form)).Outcome);
        return await _db.Events.Find(e => e.Slug == form.Slug).SingleAsync();
    }

    [Fact]
    public async Task DeleteEvent_NewInterest_RequiresFreshReview()
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var reader = new EventsService(_db, TimeProvider.System);
        var ev = await Publish(staff);
        var viewed = await staff.ListAsync();
        var reviewedVersion = viewed.Events.Single(e => e.Id == ev.Id).Version;
        var displayed = viewed.InterestCounts.GetValueOrDefault(ev.Id);
        Assert.Equal(0, displayed);
        var response = await reader.SetInterest(ev.Slug, await TestMemberIdAsync(), true, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
        Assert.Equal(Outcome.Success, response.Outcome);
        var before = await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id);
        Assert.Equal(1L, before);
        var deletion = await staff.DeleteAsync(ev.Id, reviewedVersion);
        var after = await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id);
        log.WriteLine($"displayed={displayed}, saved={before}, delete={deletion.Outcome}, interestsAfter={after}, eventRemains={await staff.FindAsync(ev.Id) != null}");
        Assert.Equal(before, after);
        Assert.NotNull(await staff.FindAsync(ev.Id));
    }

    [Fact]
    public async Task SetInterest_ChangedVenue_RequiresFreshReview()
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var reader = new EventsService(_db, TimeProvider.System);
        var ev = await Publish(staff);
        var form = EventInput.FromEvent(ev);
        form.Venue = "East gate";
        form.ItineraryText = "06:45 - Gather at the east gate";
        Assert.Equal(Outcome.Success, (await staff.SaveAsync(form)).Outcome);
        var user = await TestMemberIdAsync();
        var result = await reader.SetInterest(ev.Slug, user, true, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
        var rows = await _db.Interests.CountDocumentsAsync(i => i.UserId == user && i.EventId == ev.Id);
        log.WriteLine($"reviewed={ev.Venue}, now={(await staff.FindAsync(ev.Id))?.Venue}, write={result.Outcome}, stored={rows}");
        Assert.Equal(0L, rows);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2030-04-10T06:30:00+07:00");
    }

    [Theory]
    [InlineData(false, "05:00 - Mandatory check-in on the first morning")]
    [InlineData(true, "05:00 - Mandatory check-in on the first morning")]
    [InlineData(false, "05:00 AM - Mandatory check-in on the first morning")]
    public async Task SetInterest_MandatoryArrival_PreventsLateRegistration(bool overnight, string step)
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var form = Walk();
        if (overnight) form.EndDate = "2030-04-11T09:00";
        form.ItineraryText = step + "\n07:00 - Begin walk";
        var save = await staff.SaveAsync(form);
        log.WriteLine($"overnight={overnight}, itinerary={step}, meeting={form.MeetingTime}, publish={save.Outcome}");
        if (save.Outcome == Outcome.Invalid) { Assert.Equal("ItineraryText",save.Field); return; }
        var ev = await _db.Events.Find(e => e.Slug == form.Slug).SingleAsync();
        var result = await new EventsService(_db, new Clock()).SetInterest(ev.Slug, await TestMemberIdAsync(), true, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
        log.WriteLine($"06:30 local registration={result.Outcome}");
        Assert.NotEqual(Outcome.Success, result.Outcome);
    }

    [Fact]
    public async Task ChangedDayOrPlace_ReachesOnlyTheMembersWhoHadRegistered()
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var ev = await Publish(staff);
        var (early, late) = (new EventInterest { EventId = ev.Id, UserId = new User().Id }, new EventInterest { EventId = ev.Id, UserId = new User().Id });
        early.CreatedAt = DateTime.UtcNow.AddHours(-1);
        late.CreatedAt = DateTime.UtcNow.AddHours(1);
        await _db.Interests.InsertManyAsync([early, late]);
        async Task<string?> Told(EventInterest who)
        {
            var body = System.Text.Json.JsonSerializer.SerializeToElement((await new AccountService(_db).Index(who.UserId)).Value);
            return body.GetProperty("changes").TryGetProperty(ev.Id, out var text) ? text.GetString() : null;
        }
        async Task Edit(Action<EventInput> change)
        {
            var form = EventInput.FromEvent((await staff.FindAsync(ev.Id))!);
            change(form);
            Assert.Equal(Outcome.Success, (await staff.SaveAsync(form)).Outcome);
        }

        await Edit(form => form.Description += " More words.");
        Assert.Null(await Told(early));
        await Edit(form => form.Venue = "South gate");
        Assert.Equal($"The meeting point changed. It was {ev.Venue}.", await Told(early));
        Assert.Null(await Told(late));
        await Edit(form => { form.EndDate = form.EndDate!.Replace("2030-", "2031-"); form.StartDate = form.StartDate!.Replace("2030-", "2031-"); });
        // The second change does not hide the first.
        Assert.StartsWith("The time changed. It was ", await Told(early));
        Assert.Contains("2030", await Told(early));
        Assert.EndsWith($" The meeting point changed. It was {ev.Venue}.", await Told(early));
        // Another move still names the day that the member had registered for.
        await Edit(form => { form.EndDate = form.EndDate!.Replace("2031-04-10", "2031-04-12"); form.StartDate = form.StartDate!.Replace("2031-04-10", "2031-04-12"); });
        Assert.Contains("10 Apr 2030", await Told(early));
        Assert.DoesNotContain("2031", await Told(early));
        // Back at the first place, the member reads which one came between.
        await Edit(form => form.Venue = ev.Venue);
        Assert.EndsWith("The meeting point changed. It was South gate.", await Told(early));
        Assert.Null(await Told(late));
    }

    [Fact]
    public async Task OpenEditForm_SurvivesWhatMembersDo_ButNotAnotherEdit()
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var visitor = new EventsService(_db, TimeProvider.System);
        var ev = await Publish(staff);
        EventInput Open(Event from) { var form = EventInput.FromEvent(from); form.Description += " Bring water."; return form; }
        var open = Open(ev);
        var member = await TestMemberIdAsync();
        foreach (var interested in new[] { true, false, true })
            Assert.Equal(Outcome.Success, (await visitor.SetInterest(ev.Slug, member, interested, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion)).Outcome);
        Assert.NotEqual(ev.Version, (await staff.FindAsync(ev.Id))!.Version);
        Assert.Equal(Outcome.Success, (await staff.SaveAsync(open)).Outcome);
        Assert.True(await _db.Interests.Find(i => i.EventId == ev.Id && i.UserId == member).AnyAsync());
        Assert.Equal(EditResult.Conflict, await staff.SaveAsync(open));
    }

    [Fact]
    public async Task DeleteEvent_ChangedMembersWithSameCount_RequiresFreshReview()
    {
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        var ev = await Publish(staff);
        var service = new EventsService(_db, TimeProvider.System);
        Task<OperationResult> Choose(string id, bool value) =>
            service.SetInterest(ev.Slug, id, value, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
        var first = await TestMemberIdAsync();
        Assert.Equal(Outcome.Success, (await Choose(first, true)).Outcome);
        var reviewed = (await staff.FindAsync(ev.Id))!.Version;
        await Choose(first, true);
        Assert.Equal(reviewed, (await staff.FindAsync(ev.Id))!.Version);
        await Choose(first, false);
        await Choose(ObjectId.GenerateNewId().ToString(), true);
        Assert.NotEqual(Outcome.Success, (await staff.DeleteAsync(ev.Id, reviewed)).Outcome);
        Assert.Equal(1L, await _db.Interests.CountDocumentsAsync(x => x.EventId == ev.Id));
        var current = await staff.FindAsync(ev.Id);
        Assert.NotNull(current);
        // Even a fresh review cannot remove a programme that somebody registered for.
        Assert.NotEqual(Outcome.Success, (await staff.DeleteAsync(ev.Id, current.Version)).Outcome);
        await _db.Interests.DeleteManyAsync(x => x.EventId == ev.Id);
        Assert.Equal(Outcome.Success, (await staff.DeleteAsync(ev.Id, current.Version)).Outcome);
    }

    [Theory]
    [InlineData("2030-04-10 06:45 - Meet\n2030-04-11 07:00 - Return", true)]
    [InlineData("2030-04-10 05:00 - Early arrival", false)]
    [InlineData("2030-04-11 08:00 - Finish\n2030-04-10 07:00 - Start", false)]
    [InlineData("2030-04-11 10:00 - Late", false)]
    public async Task SaveEvent_OvernightItinerary_EnforcesLocalTimeOrder(string text, bool allowed)
    {
        var walk = Walk();
        walk.EndDate = "2030-04-11T09:00";
        walk.ItineraryText = text;
        using var scope = _factory.Services.CreateScope();
        var staff = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        Assert.Equal(allowed ? Outcome.Success : Outcome.Invalid, (await staff.SaveAsync(walk)).Outcome);
    }
}
