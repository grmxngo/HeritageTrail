using System.Net;
using System.Text.Json;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class ProgrammeOperationsTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private static async Task<HttpResponseMessage> Post(HttpClient client, string from, string to,
        params (string Name, string Value)[] fields)
    {
        var form = fields.ToDictionary(x => x.Name, x => x.Value);
        form["__RequestVerificationToken"] = await Http.TokenAsync(client, from);
        return await client.PostAsync(to, new FormUrlEncodedContent(form));
    }

    [Fact]
    public async Task PublicProgress_CountsOnlyCheckInsThatHaveNotBeenUndone()
    {
        var ev = new Event { Slug = Guid.NewGuid().ToString("N") };
        await _db.Events.InsertOneAsync(ev);
        EventInterest Member() => new() { EventId = ev.Id, UserId = MongoDB.Bson.ObjectId.GenerateNewId().ToString() };
        var present = Member();
        var reversed = Member();
        present.CheckedInAt = reversed.CheckedInAt = DateTime.UtcNow;
        await _db.Interests.InsertManyAsync([Member(), present, reversed]);
        await _db.Interests.UpdateOneAsync(i => i.Id == reversed.Id,
            Builders<EventInterest>.Update.Set(i => i.CheckedInAt, null));
        using var guest = _factory.NewPeer();
        foreach (var suffix in new[] { "", "/interest" })
        {
            var json = await guest.GetStringAsync("/api/v1/events/" + ev.Slug + suffix);
            var counts = JsonDocument.Parse(json).RootElement.GetProperty("progress");
            Assert.Equal(3, counts.GetProperty("registered").GetInt32());
            Assert.Equal(1, counts.GetProperty("present").GetInt32());
            Assert.DoesNotContain(present.UserId, json);
        }
    }

    [Fact]
    public async Task StaffWorkflow_ScopesAttendanceAndKeepsPhotosPrivateUntilApproved()
    {
        var admin = await _factory.AdminAsync();
        var member = await _factory.MemberAsync();
        var email = UniqueEmail("coordinator");
        (await RegisterAsync(email)).EnsureSuccessStatusCode();
        var account = await _db.Users.Find(u => u.Email == email).SingleAsync();
        var rolePath = $"/admin/members/{account.Id}/role";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "/admin/members", rolePath, ("role", "admin"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "/admin/members", rolePath, ("role", "coordinator"))).StatusCode);
        using var staff = _factory.NewPeer();
        var login = await Http.LoginAsync(staff, email, "Password123");
        Assert.Equal("/staff", login.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await staff.GetAsync("/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await member.GetAsync("/staff")).StatusCode);

        var ev = new Event
        {
            Title = "Staff practice", Slug = Guid.NewGuid().ToString("N"), Venue = "West gate",
            StartDate = DateTime.UtcNow.AddMinutes(-1), EndDate = DateTime.UtcNow.AddHours(1),
            Itinerary = ["Entrance", "Courtyard"]
        };
        await _db.Events.InsertOneAsync(ev);
        var registration = new EventInterest { EventId = ev.Id, UserId = await TestMemberIdAsync() };
        await _db.Interests.InsertOneAsync(registration);
        var path = "/staff/" + ev.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, path, path + "/assign", ("revision","0"),
            ("coordinator", account.Id), ("minimum","1"), ("capacity","2"))).StatusCode);
        Assert.Contains(ev.Title, await staff.GetStringAsync("/staff"));
        Assert.DoesNotContain(TestAppFactory.MemberEmail, await staff.GetStringAsync(path));
        Assert.DoesNotContain(account.Id, await member.GetStringAsync("/api/v1/events/" + ev.Slug));
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsync(path + "/advance", null)).StatusCode);
        Task<Event> State() => _db.Events.Find(x => x.Id == ev.Id).SingleAsync();
        Task<HttpResponseMessage> Advance(int rev) => Post(staff, path, path + "/advance", ("revision", rev.ToString()));
        await Advance(1);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(staff, path, path + "/assign", ("revision","1"),
            ("coordinator", account.Id), ("minimum","1"), ("capacity","8"))).StatusCode);
        Assert.Equal(2, (await State()).Capacity);
        Assert.Equal(0, (await State()).CurrentStep);
        var statusUrl = $"/api/v1/events/{ev.Slug}/interest";
        var waiting = JsonDocument.Parse(await member.GetStringAsync(statusUrl)).RootElement.GetProperty("progress");
        Assert.Equal(1, waiting.GetProperty("registered").GetInt32());
        Assert.Equal(0, waiting.GetProperty("present").GetInt32());
        await Post(staff, path, path + "/attendance", ("revision","1"), ("registration", registration.Id), ("present","true"));
        Assert.NotNull((await _db.Interests.Find(i => i.Id == registration.Id).SingleAsync()).CheckedInAt);
        var personal = await member.GetAsync(statusUrl);
        Assert.True(personal.Headers.CacheControl?.NoStore);
        var mine = JsonDocument.Parse(await personal.Content.ReadAsStringAsync()).RootElement;
        Assert.True(mine.GetProperty("checkedIn").GetBoolean());
        var accountRead = await member.GetAsync("/api/v1/account");
        Assert.True(accountRead.Headers.CacheControl?.NoStore);
        var dashboard = JsonDocument.Parse(await accountRead.Content.ReadAsStringAsync()).RootElement;
        Assert.Contains(dashboard.GetProperty("checkedInEventIds").EnumerateArray(), id => id.GetString() == ev.Id);
        var profile = dashboard.GetProperty("profile");
        Assert.Equal(TestAppFactory.MemberEmail, profile.GetProperty("email").GetString());
        Assert.False(profile.TryGetProperty("passwordHash", out _));
        Assert.Equal(1, mine.GetProperty("progress").GetProperty("registered").GetInt32());
        Assert.Equal(1, mine.GetProperty("progress").GetProperty("present").GetInt32());
        Assert.Equal(2, mine.GetProperty("progress").GetProperty("capacity").GetInt32());
        using var guest = _factory.NewPeer();
        var visible = await guest.GetStringAsync(statusUrl);
        Assert.False(JsonDocument.Parse(visible).RootElement.GetProperty("checkedIn").GetBoolean());
        Assert.Equal(1, JsonDocument.Parse(visible).RootElement.GetProperty("progress").GetProperty("present").GetInt32());
        Assert.DoesNotContain(account.Id, visible);
        Assert.DoesNotContain(registration.UserId, visible);
        Assert.DoesNotContain(registration.Id, visible);
        await Task.WhenAll(Advance(2), Advance(2));
        Assert.Equal(1, (await State()).CurrentStep);

        async Task Submit(int revision)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(await Http.TokenAsync(staff, path)), "__RequestVerificationToken");
            form.Add(new StringContent(revision.ToString()), "revision");
            form.Add(new StringContent("Walk photo " + ev.Slug), "caption");
            form.Add(new ByteArrayContent(PixelPng), "photo", "walk.png");
            Assert.Equal(HttpStatusCode.Redirect, (await staff.PostAsync(path + "/photos", form)).StatusCode);
        }
        await Submit(3);
        await Advance(4);
        await Submit(3); // stale form from stop 1
        var pending = await _db.ProgrammePhotos.Find(x => x.EventId == ev.Id).SingleAsync();
        Assert.Equal(1, pending.Step);
        var running = JsonDocument.Parse(await guest.GetStringAsync(statusUrl)).RootElement;
        Assert.Equal(2, running.GetProperty("progress").GetProperty("currentStep").GetInt32());
        Assert.Empty(running.GetProperty("photos").EnumerateArray());
        var review = path + "/photos/" + pending.Id;
        Assert.Equal(HttpStatusCode.Redirect, (await member.GetAsync(review)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await staff.GetAsync(review)).StatusCode);
        Assert.Equal("image/webp", (await admin.GetAsync(review)).Content.Headers.ContentType?.MediaType);
        Task<HttpResponseMessage> Publish() => Post(admin, path, review, ("decision","publish"));
        await Publish();
        Assert.DoesNotContain(pending.Caption, await member.GetStringAsync("/api/v1/gallery"));
        await Advance(5);
        Assert.NotNull((await State()).FinishedAt);
        Assert.Contains("1 to review", await admin.GetStringAsync("/admin/events"));
        Assert.Equal(HttpStatusCode.Redirect, (await Post(staff, path, review, ("decision","publish"))).StatusCode);
        Assert.False(await _db.Gallery.Find(g => g.RefId == ev.Id).AnyAsync());
        _factory.Assets.WritesBeforeFailure = 0;
        try { await Publish(); }
        finally { _factory.Assets.WritesBeforeFailure = null; }
        Assert.True(await _db.ProgrammePhotos.Find(x => x.Id == pending.Id).AnyAsync());
        await Task.WhenAll(Publish(), Publish());
        var published = await _db.Gallery.Find(g => g.RefId == ev.Id).SingleAsync();
        Assert.True(_factory.Assets.Objects.ContainsKey(published.ImageUrl));
        var final = JsonDocument.Parse(await guest.GetStringAsync(statusUrl)).RootElement;
        Assert.True(final.GetProperty("progress").GetProperty("finished").GetBoolean());
        Assert.Equal(1, Assert.Single(final.GetProperty("photos").EnumerateArray()).GetProperty("step").GetInt32());
        Assert.Equal(published.Id, Assert.Single(final.GetProperty("photos").EnumerateArray()).GetProperty("id").GetString());
        Assert.Contains(pending.Caption, await member.GetStringAsync("/api/v1/gallery"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(review)).StatusCode);
        await Post(admin, "/admin/members", rolePath, ("role", "user"));
        Assert.Equal(HttpStatusCode.Redirect, (await staff.GetAsync(path)).StatusCode);
    }

    [Fact]
    public void AttendanceWindow_UsesMeetingAndMinimum_WithoutEarlyOrLateDeparture()
    {
        var start = DateTime.UtcNow.Date.AddHours(8);
        var meeting = start.AddMinutes(-15);
        var ev = new Event { StartDate = start, MeetingDate = meeting, EndDate = start.AddHours(1),
            Minimum = 2, Itinerary = ["Gate"] };
        Assert.False(ev.CanCheckIn(meeting.AddMinutes(-31)));
        Assert.True(ev.CanCheckIn(meeting.AddMinutes(-30)));
        Assert.False(ev.CanStart(meeting.AddSeconds(-1), 2));
        Assert.False(ev.CanStart(meeting, 1));
        Assert.True(ev.CanStart(meeting, 2));
        Assert.False(ev.CanStart(ev.EndDate, 3));
        ev.CurrentStep = 1;
        Assert.False(ev.CanCheckIn(start));
        Assert.False(ev.CanStart(start, 2));
    }

    [Fact]
    public async Task Capacity_ConcurrentRegistrationsRespectLastPlaceAndAllowWithdrawal()
    {
        var ev = new Event { Title = "Small group", Slug = Guid.NewGuid().ToString("N"),
            StartDate = DateTime.UtcNow.Date.AddDays(1), EndDate = DateTime.UtcNow.AddDays(2), Capacity = 1 };
        await _db.Events.InsertOneAsync(ev);
        var service = new EventsService(_db, TimeProvider.System);
        Task<OperationResult> Set(string id, bool join) =>
            service.SetInterest(ev.Slug, id, join, ev.StartDate, ev.StartDate, ev.AttendanceVersion);
        var people = Enumerable.Range(0, 6).Select(_ => new User().Id).ToArray();
        var results = await Task.WhenAll(people.Select(person => Set(person, true)));
        Assert.Single(results, x => x.Outcome == Outcome.Success);
        var winner = await _db.Interests.Find(i => i.EventId == ev.Id).SingleAsync();
        Assert.Equal(Outcome.Success, (await Set(winner.UserId, true)).Outcome);
        Assert.Equal(Outcome.Success, (await Set(winner.UserId, false)).Outcome);
        Assert.Equal(Outcome.Success, (await Set(await TestMemberIdAsync(), true)).Outcome);
    }
}
