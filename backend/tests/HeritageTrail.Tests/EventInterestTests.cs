using System.Net;
using System.Net.Http.Json;
using System.Text;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class EventInterestTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task LastPlace_RepeatSucceeds_AnotherMemberMustWaitForCancellation()
    {
        var member = _client;
        await HttpApi.LoginAsync(member, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = new Event { Slug = "capacity-" + Guid.NewGuid().ToString("N"), Capacity = 1,
            StartDate = DateTime.UtcNow.Date.AddDays(3), EndDate = DateTime.UtcNow.Date.AddDays(4) };
        await _db.Events.InsertOneAsync(ev);
        var path = $"/api/v1/events/{ev.Slug}/interest";
        var request = new { interested = true, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion };
        try
        {
            var row = new EventInterest { EventId = ev.Id, UserId = MongoDB.Bson.ObjectId.GenerateNewId().ToString() };
            await _db.Interests.InsertOneAsync(row);
            var denied = await member.PostAsJsonAsync(path, request);
            Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
            Assert.Contains("Fully booked", await denied.BodyAsync());
            await _db.Interests.DeleteOneAsync(i => i.Id == row.Id);
            var attempts = await Task.WhenAll(member.PostAsJsonAsync(path, request), member.PostAsJsonAsync(path, request));
            Assert.All(attempts, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));
        }
        finally
        {
            await _db.Interests.DeleteManyAsync(i => i.EventId == ev.Id);
            await _db.Events.DeleteOneAsync(e => e.Id == ev.Id);
        }
    }

    [Fact]
    public async Task SetInterest_AnonymousUser_ReturnsJson401()
    {
        var response = await _client.PostAsync("/api/v1/events/temple-walk-angkor/interest",
            new StringContent("{\"interested\":true}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task SetInterest_RepeatedRequests_PreservesMemberIntent()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "temple-walk-angkor").SingleAsync();
        var member = await TestMemberIdAsync();
        var path = $"/api/v1/events/{ev.Slug}/interest";

        // Two tabs both intend to register. Repeating either command must keep the same row or absence.
        foreach (var interested in new[] { true, false })
        {
            var first = await _client.PostAsJsonAsync(path, new { interested, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var rows = await _db.Interests.Find(i => i.EventId == ev.Id && i.UserId == member).ToListAsync();
            Assert.Equal(interested ? 1 : 0, rows.Count);
            var repeat = await _client.PostAsJsonAsync(path, new { interested, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
            using var state = Json(await repeat.BodyAsync());
            Assert.Equal(interested, state.RootElement.GetProperty("interested").GetBoolean());
            var after = await _db.Interests.Find(i => i.EventId == ev.Id && i.UserId == member).ToListAsync();
            Assert.Equal(rows.Select(i => i.Id), after.Select(i => i.Id));
        }
    }

    [Fact]
    public async Task SetInterest_ConcurrentRegistrations_CreatesOneRow()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "colosseum-night-walk").SingleAsync();
        var member = await TestMemberIdAsync();
        var path = $"/api/v1/events/{ev.Slug}/interest";
        // Send identical requests without waiting for the first response.
        var responses = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => _client.PostAsJsonAsync(path, new { interested = true, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion })));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(row => row.EventId == ev.Id && row.UserId == member));
        await _client.PostAsJsonAsync(path, new { interested = false, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
    }

    [Fact]
    public async Task SetInterest_MissingIntent_PreservesRecord()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        const string path = "/api/v1/events/giza-plateau-walk/interest";
        var before = await _client.GetStringAsync(path);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(path, new { })).StatusCode);
        Assert.Equal(before, await _client.GetStringAsync(path));
    }

    [Fact]
    public async Task SetInterest_MissingStart_RejectsRequest()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        const string path = "/api/v1/events/giza-plateau-walk/interest";
        var before = await _client.GetStringAsync(path);
        var response = await _client.PostAsJsonAsync(path, new { interested = true });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await _client.GetStringAsync(path));
    }

    [Fact]
    public async Task SetInterest_MissingDeadline_RejectsEarlyMeeting()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        const string path = "/api/v1/events/temple-walk-angkor/interest";
        var before = await _client.GetStringAsync(path);
        using var status = Json(before);
        var startDate = status.RootElement.GetProperty("startDate").GetDateTime();
        Assert.True(status.RootElement.GetProperty("registrationClosesAt").GetDateTime() < startDate);
        Assert.False(status.RootElement.GetProperty("registrationClosed").GetBoolean());
        var response = await _client.PostAsJsonAsync(path, new { interested = true, startDate });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await _client.GetStringAsync(path));
    }

    [Fact]
    public async Task SetInterest_RescheduledEvent_RejectsOldStart()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        const string path = "/api/v1/events/petra-by-night/interest";
        var before = await _client.GetStringAsync(path);
        using var status = Json(before);
        var startDate = status.RootElement.GetProperty("startDate").GetDateTime().AddHours(-1);
        var response = await _client.PostAsJsonAsync(path, new { interested = true, startDate, registrationClosesAt = status.RootElement.GetProperty("registrationClosesAt").GetDateTime(), attendanceVersion = status.RootElement.GetProperty("attendanceVersion").GetInt64() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await _client.GetStringAsync(path));
    }

    [Fact]
    public async Task SetInterest_PastEvent_RejectsRequest()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "ming-wall-walk").FirstOrDefaultAsync();
        Assert.NotNull(ev);

        var resp = await _client.PostAsJsonAsync($"/api/v1/events/{ev.Slug}/interest",
            new { interested = true, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var count = await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id);
        Assert.Equal(0, count);
    }
}
