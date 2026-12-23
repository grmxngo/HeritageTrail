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
        var path = $"/api/v1/events/{ev.Slug}/interest";

        // Two tabs both intend to register. Repeating either command must keep the same row or absence.
        foreach (var interested in new[] { true, false })
        {
            var first = await _client.PostAsJsonAsync(path, new { interested, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var rows = await _db.Interests.Find(i => i.EventId == ev.Id).ToListAsync();
            Assert.Equal(interested ? 1 : 0, rows.Count);
            var repeat = await _client.PostAsJsonAsync(path, new { interested, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion });
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
            using var state = Json(await repeat.BodyAsync());
            Assert.Equal(interested, state.RootElement.GetProperty("interested").GetBoolean());
            var progress = state.RootElement.GetProperty("progress");
            Assert.Equal(rows.Count, progress.GetProperty("registered").GetInt32());
            Assert.Equal(0, progress.GetProperty("present").GetInt32());
            var after = await _db.Interests.Find(i => i.EventId == ev.Id).ToListAsync();
            Assert.Equal(rows.Select(i => i.Id), after.Select(i => i.Id));
        }
    }

    [Fact]
    public async Task SetInterest_ConcurrentRegistrations_CreatesOneRow()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "colosseum-night-walk").SingleAsync();
        var path = $"/api/v1/events/{ev.Slug}/interest";
        // Send identical requests without waiting for the first response.
        var responses = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => _client.PostAsJsonAsync(path, new { interested = true, startDate = ev.StartDate, registrationClosesAt = ev.RegistrationClosesAt, ev.AttendanceVersion })));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(row => row.EventId == ev.Id));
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
