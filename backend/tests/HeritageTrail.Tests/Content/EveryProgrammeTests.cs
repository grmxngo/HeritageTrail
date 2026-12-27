using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class EveryProgrammeTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private async Task<JsonElement> GetAsync(string path)
    {
        using var visitor = _factory.NewPeer();
        return Json(await visitor.GetStringAsync(path)).RootElement;
    }

    [Theory]
    [MemberData(nameof(TestData.EventSlugs), MemberType = typeof(TestData))]
    public async Task Programme_Schedule_IsOrderedOnTheVenueClock(string slug)
    {
        var walk = await _db.Events.Find(e => e.Slug == slug).SingleAsync();
        Assert.True(VenueTimeZones.TryResolve(walk.TimeZone, out _));
        Assert.True(walk.RegistrationClosesAt <= walk.StartDate && walk.StartDate < walk.EndDate);
        var start = VenueTimeZones.Local(walk.RegistrationClosesAt, walk.TimeZone);
        var end = VenueTimeZones.Local(walk.EndDate, walk.TimeZone);
        Assert.InRange(start.Hour, 4, 22);
        var times = walk.Itinerary.Select(step => Regex.Match(step, @"^\d\d:\d\d")).Where(m => m.Success)
            .Select(m => start.Date + TimeOnly.Parse(m.Value).ToTimeSpan()).ToList();
        Assert.NotEmpty(times);
        Assert.Equal(times.Order(), times);
        Assert.InRange(times[0], start, end);
        Assert.InRange(times[^1], start, end);
    }

    [Theory]
    [MemberData(nameof(TestData.EventSlugs), MemberType = typeof(TestData))]
    public async Task Programme_PublicPage_HasVenueDescriptionAndItsPlace(string slug)
    {
        var walk = await GetAsync("/api/v1/events/" + slug);
        foreach (var field in new[] { "title", "description", "venue", "timeZone" })
            Assert.False(string.IsNullOrWhiteSpace(TestData.Text(walk, field)), field);
        Assert.EndsWith("Z", TestData.Text(walk, "startDate"));
        Assert.EndsWith("Z", TestData.Text(walk, "endDate"));
        var place = TestData.Text(walk.GetProperty("site"), "slug");
        var programmes = await GetAsync($"/api/v1/sites/{place}/events");
        Assert.Contains(slug, programmes.EnumerateArray().Select(e => TestData.Text(e, "slug")));
    }

    [Theory]
    [MemberData(nameof(TestData.EventSlugs), MemberType = typeof(TestData))]
    public async Task Programme_TypeFilter_ListsItUnderOneTypeOnly(string slug)
    {
        var type = (await _db.Events.Find(e => e.Slug == slug).SingleAsync()).Type;
        foreach (var code in EventTypes.All.Keys)
        {
            var items = (await GetAsync($"/api/v1/events?all=true&type={code}")).GetProperty("items").EnumerateArray();
            Assert.Equal(code == type, items.Any(e => TestData.Text(e, "slug") == slug));
        }
    }

    [Theory]
    [MemberData(nameof(TestData.EventSlugs), MemberType = typeof(TestData))]
    public async Task Programme_SavedUnchanged_KeepsTimesAndDoesNotInvalidateVisitors(string slug)
    {
        var before = await _db.Events.Find(e => e.Slug == slug).SingleAsync();
        var html = await (await _factory.AdminAsync()).GetStringAsync($"/admin/events/{before.Id}/edit");
        Assert.Contains($"value=\"{EventInput.FormatLocal(before.StartDate, before.TimeZone)}\"", html);
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<AdminEventsService>().SaveAsync(EventInput.FromEvent(before));
        if (before.Finished)
        {
            Assert.NotEqual(Outcome.Success, result.Outcome);
            Assert.Contains("finished", result.Message);
        }
        else Assert.True(result.Outcome == Outcome.Success, result.Message);
        var after = await _db.Events.Find(e => e.Slug == slug).SingleAsync();
        Assert.Equal(before.AttendanceVersion, after.AttendanceVersion);
        after.Revision = before.Revision;
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
    }

    [Theory]
    [MemberData(nameof(TestData.EventSlugs), MemberType = typeof(TestData))]
    public async Task Programme_MemberInterest_FollowsTheRegistrationDeadline(string slug)
    {
        var member = await _factory.MemberAsync();
        var id = await TestMemberIdAsync();
        var walk = await _db.Events.Find(e => e.Slug == slug).SingleAsync();
        Task<HttpResponseMessage> SendAsync(bool interested) => member.PostAsJsonAsync($"/api/v1/events/{slug}/interest", new
        {
            interested, startDate = walk.StartDate, registrationClosesAt = walk.RegistrationClosesAt, attendanceVersion = walk.AttendanceVersion
        });
        if (walk.RegistrationClosesAt <= DateTime.UtcNow)
        {
            // The archive stays readable but nobody can join a finished walk.
            using var refused = await SendAsync(true);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("Registration has closed", await refused.BodyAsync());
            Assert.False(await _db.Interests.Find(i => i.EventId == walk.Id && i.UserId == id).AnyAsync());
            return;
        }

        if (await _db.Interests.CountDocumentsAsync(i => i.EventId == walk.Id) >= walk.Capacity &&
            !await _db.Interests.Find(i => i.EventId == walk.Id && i.UserId == id).AnyAsync())
        {
            using var full = await SendAsync(true);
            Assert.Equal(HttpStatusCode.BadRequest, full.StatusCode);
            Assert.Contains("Fully booked", await full.BodyAsync());
            Assert.Equal(walk.Capacity, await _db.Interests.CountDocumentsAsync(i => i.EventId == walk.Id));
            return;
        }
        async Task<bool> SetAsync(bool interested)
        {
            using var response = await SendAsync(interested);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Json(await member.GetStringAsync($"/api/v1/events/{slug}/interest")).RootElement.GetProperty("interested").GetBoolean();
        }

        Assert.True(await SetAsync(true));
        Assert.True(await SetAsync(true));
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == walk.Id && i.UserId == id));
        Assert.Contains(slug, await member.GetStringAsync("/api/v1/account"));
        var staff = await (await _factory.AdminAsync()).GetStringAsync($"/admin/events/{walk.Id}/interested");
        Assert.Contains(TestAppFactory.MemberEmail, staff);
        Assert.False(await SetAsync(false));
        Assert.False(await SetAsync(false));
        Assert.Equal(0, await _db.Interests.CountDocumentsAsync(i => i.EventId == walk.Id && i.UserId == id));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"interested\":true}")]
    [InlineData("{\"interested\":null}")]
    [InlineData("{\"interested\":true,\"startDate\":\"2030-01-01T00:00:00Z\"}")]
    [InlineData("{\"interested\":true,\"startDate\":\"2030-01-01T00:00:00Z\",\"registrationClosesAt\":\"2030-01-01T00:00:00Z\"}")]
    [InlineData("{\"interested\":true,\"startDate\":\"2030-01-01T00:00:00Z\",\"registrationClosesAt\":\"2030-01-01T00:00:00Z\",\"attendanceVersion\":0}")]
    [InlineData("{\"interested\":\"yes\"}")]
    public async Task Interest_IncompleteOrOutdatedChoice_ChangesNothing(string body)
    {
        var slug = (await _db.Events.Find(_ => true).FirstAsync()).Slug;
        var before = await _db.Interests.CountDocumentsAsync(_ => true);
        using var response = await (await _factory.MemberAsync()).PostAsync($"/api/v1/events/{slug}/interest",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await _db.Interests.CountDocumentsAsync(_ => true));
    }

    [Theory]
    [InlineData("seminar")]
    [InlineData("Walk")]
    [InlineData("walk,cultural")]
    [InlineData("$ne")]
    public async Task ProgrammeList_UnknownType_IsABadRequest(string type)
    {
        using var visitor = _factory.NewPeer();
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync("/api/v1/events?type=" + type)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(TestData.AboutSlugs), MemberType = typeof(TestData))]
    public async Task AboutPage_IsWrittenAndOpensInTheStaffForm(string slug)
    {
        var page = await GetAsync("/api/v1/about/" + slug);
        Assert.NotEmpty(TestData.Text(page, "title"));
        Assert.True(TestData.Text(page, "content").Length > 60);
        Assert.Contains("name=\"Page.Content\"", await (await _factory.AdminAsync()).GetStringAsync("/admin/about/" + slug));
    }

    [Fact]
    public async Task Gallery_EveryPhotograph_LinksToAnExistingPage()
    {
        foreach (var photo in (await GetAsync("/api/v1/gallery")).EnumerateArray())
        {
            Assert.NotEmpty(TestData.Text(photo, "caption"));
            var id = TestData.Text(photo, "refId");
            var url = TestData.Text(photo, "refUrl");
            using var visitor = _factory.NewPeer();
            Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/api/v1" + url)).StatusCode);
            var related = await GetAsync($"/api/v1/gallery/related?refType={TestData.Text(photo, "refType")}&refId={id}");
            Assert.Contains(TestData.Text(photo, "id"), related.EnumerateArray().Select(p => TestData.Text(p, "id")));
        }
    }

    [Theory]
    [InlineData("refType=page&refId=0123456789abcdef01234567")]
    [InlineData("refType=site&refId=petra")]
    [InlineData("refType=site&refId=")]
    [InlineData("refType=&refId=0123456789abcdef01234567")]
    [InlineData("")]
    public async Task RelatedPhotographs_InvalidReference_IsABadRequest(string query)
    {
        using var visitor = _factory.NewPeer();
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync("/api/v1/gallery/related?" + query)).StatusCode);
    }
}
