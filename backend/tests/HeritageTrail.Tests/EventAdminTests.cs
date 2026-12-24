using System.Net;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class EventAdminTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task SaveEvent_EndBeforeStart_RejectsRequest()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Schedule",
            ["slug"] = "broken-schedule",
            ["type"] = "walk",
            ["description"] = "Ends before it starts.",
            ["startDate"] = "2026-01-03T10:00",
            ["endDate"] = "2026-01-02T10:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        // The form comes back (HTTP 200, not a redirect) with the message and the typed title still in place.
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var form = await resp.BodyAsync();
        Assert.Contains("end date must be after the start date", form);
        Assert.Contains("value=\"Broken Schedule\"", form);

        // Nothing was stored.
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    [Fact]
    public async Task SaveEvent_UnreadableDate_RejectsRequest()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Unreadable Date",
            ["slug"] = "unreadable-date",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "not-a-date",
            ["endDate"] = "2030-01-05T11:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Enter a valid start date and time", await resp.BodyAsync());
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    [Fact]
    public async Task SaveEvent_UnknownType_RejectsRequest()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);

        var token = await Http.TokenAsync(_client, "/admin/events/new");
        await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Kind",
            ["slug"] = "broken-kind",
            ["type"] = "bogus",
            ["description"] = "x",
            ["startDate"] = "2027-01-03T10:00",
            ["endDate"] = "2027-01-03T11:00",
            ["timeZone"] = "Europe/Rome",
            ["venue"] = "Nowhere"
        }));

        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    [Fact]
    public async Task SaveEvent_LocalTimes_StoresUtcAndVenueZone()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var token = await Http.TokenAsync(_client, "/admin/events/new");

        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Test Venue Clock",
            ["slug"] = "test-venue-clock",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "2030-01-05T19:30",
            ["endDate"] = "2030-01-05T21:00",
            ["timeZone"] = "Europe/Rome",
            ["itineraryText"] = "Meet at the gate", ["venue"] = "Colosseum south entrance"
        }));
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);

        var ev = Json(await _client.GetStringAsync("/api/v1/events/test-venue-clock")).RootElement;
        Assert.Equal("Europe/Rome", ev.GetProperty("timeZone").GetString());
        // 19:30 in Rome is one hour earlier in UTC in January (central European winter time). The trailing Z is
        // part of the contract: it is what makes a browser read the text as an instant and not as local time.
        Assert.Equal("2030-01-05T18:30:00Z", ev.GetProperty("startDate").GetString());
        Assert.Equal("2030-01-05T20:00:00Z", ev.GetProperty("endDate").GetString());

        // The edit form hands the times back as they were typed, so saving again does not shift them.
        var form = await _client.GetStringAsync($"/admin/events/{ev.GetProperty("id").GetString()}/edit");
        Assert.Contains("value=\"2030-01-05T19:30\"", form);
        Assert.Contains("value=\"2030-01-05T21:00\"", form);
    }

    // Each operating system lists other zones. The form must keep the saved one, or the next save moves the programme.
    [Fact]
    public async Task EditEvent_ZoneOutsideTheList_StaysSelected()
    {
        const string zone = "Asia/Istanbul";
        Assert.DoesNotContain(zone, VenueTimeZones.Others());
        Assert.True(VenueTimeZones.TryResolve(zone, out _));
        var id = (await _db.Events.Find(e => e.Slug == "temple-walk-angkor").SingleAsync()).Id;
        await _db.Events.UpdateOneAsync(e => e.Id == id, Builders<Event>.Update.Set(e => e.TimeZone, zone));

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var form = await _client.GetStringAsync($"/admin/events/{id}/edit");
        Assert.Matches($"<option[^>]*(selected[^>]*value=\"{zone}\"|value=\"{zone}\"[^>]*selected)", form);
    }

    [Fact]
    public async Task SaveEvent_UnknownTimeZone_RejectsRequest()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var before = await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty);

        var token = await Http.TokenAsync(_client, "/admin/events/new");
        var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["title"] = "Broken Zone",
            ["slug"] = "broken-zone",
            ["type"] = "walk",
            ["description"] = "x",
            ["startDate"] = "2030-01-05T19:30",
            ["endDate"] = "2030-01-05T21:00",
            ["timeZone"] = "Mars/Olympus_Mons",
            ["venue"] = "Nowhere"
        }));

        // The form comes back with the message; nothing is stored.
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Choose the time zone of the venue", await resp.BodyAsync());
        Assert.Equal(before, await _db.Events.CountDocumentsAsync(FilterDefinition<Event>.Empty));
    }

    [Fact]
    public async Task SaveEvent_UnchangedWithBrowserLineBreaks_KeepsVisitorsRegistration()
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        async Task<Event> SaveAsync(Event? saved)
        {
            // Browsers send every line break of a text area as CRLF.
            var resp = await _client.PostAsync("/admin/events", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await Http.TokenAsync(_client, "/admin/events/new"),
                ["Input.Id"] = saved?.Id ?? "",
                ["Input.Revision"] = saved?.Revision.ToString() ?? "",
                ["Input.Title"] = "Two Paragraph Walk",
                ["Input.Slug"] = "two-paragraph-walk",
                ["Input.Type"] = "walk",
                ["Input.Description"] = "First paragraph.\r\nSecond paragraph.",
                ["Input.StartDate"] = "2030-01-05T19:30",
                ["Input.EndDate"] = "2030-01-05T21:00",
                ["Input.TimeZone"] = "Europe/Rome",
                ["Input.ItineraryText"] = "Meet at the gate",
                ["Input.Venue"] = "South entrance",
                ["Input.SiteId"] = "",
                ["Input.MeetingTime"] = "",
                ["Input.GuideName"] = ""
            }));
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            return await _db.Events.Find(e => e.Slug == "two-paragraph-walk").SingleAsync();
        }

        var first = await SaveAsync(null);
        Assert.Equal("First paragraph.\nSecond paragraph.", first.Description);
        var second = await SaveAsync(first);
        Assert.True(second.Revision > first.Revision);
        Assert.Equal(first.AttendanceVersion, second.AttendanceVersion);
    }
}
