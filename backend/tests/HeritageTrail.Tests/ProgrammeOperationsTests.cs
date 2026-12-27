using System.Net;
using System.Net.Http.Json;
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
    public async Task Workflow_ScopesAttendanceToTheAssignedCoordinator()
    {
        var admin = await _factory.AdminAsync();
        var member = await _factory.MemberAsync();
        var email = UniqueEmail("coordinator");
        (await RegisterAsync(email)).EnsureSuccessStatusCode();
        var account = await _db.Users.Find(u => u.Email == email).SingleAsync();
        var rolePath = $"/admin/members/{account.Id}/role";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "/admin/members/" + account.Id, rolePath, ("role", "admin"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "/admin/members/" + account.Id, rolePath, ("role", "coordinator"))).StatusCode);
        using var staff = _factory.NewPeer();
        (await Http.LoginAsync(staff, email, "Password123")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Redirect, (await staff.GetAsync("/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await member.GetAsync("/coordinator")).StatusCode);

        var ev = new Event
        {
            Title = "Practice walk", Slug = Guid.NewGuid().ToString("N"), Venue = "West gate",
            StartDate = DateTime.UtcNow.AddMinutes(-1), EndDate = DateTime.UtcNow.AddHours(1),
            Itinerary = ["Entrance", "Courtyard"]
        };
        await _db.Events.InsertOneAsync(ev);
        var registration = new EventInterest { EventId = ev.Id, UserId = await TestMemberIdAsync() };
        await _db.Interests.InsertOneAsync(registration);
        var path = "/coordinator/" + ev.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, path, path + "/assign", ("coordinator", account.Id))).StatusCode);
        Assert.Contains(ev.Title, await staff.GetStringAsync("/coordinator"));
        Assert.DoesNotContain(TestAppFactory.MemberEmail, await staff.GetStringAsync(path));
        Assert.DoesNotContain(account.Id, await member.GetStringAsync("/api/v1/events/" + ev.Slug));
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsync(path + "/finish", null)).StatusCode);
        Task<Event> State() => _db.Events.Find(x => x.Id == ev.Id).SingleAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await Post(staff, path, path + "/assign", ("coordinator", account.Id))).StatusCode);
        var statusUrl = $"/api/v1/events/{ev.Slug}/interest";
        await Post(staff, path, path + "/attendance", ("registration", registration.Id), ("present","true"));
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
        using var guest = _factory.NewPeer();
        var visible = await guest.GetStringAsync(statusUrl);
        Assert.False(JsonDocument.Parse(visible).RootElement.GetProperty("checkedIn").GetBoolean());
        Assert.DoesNotContain(account.Id, visible);
        Assert.DoesNotContain(registration.UserId, visible);
        Assert.DoesNotContain(registration.Id, visible);
        // Head counts belong to the coordinator and the admin.
        foreach (var name in new[] { "progress", "registered", "present" })
            Assert.False(JsonDocument.Parse(visible).RootElement.TryGetProperty(name, out _));
        await Post(staff, path, path + "/finish");
        Assert.NotNull((await State()).FinishedAt);
        var final = JsonDocument.Parse(await guest.GetStringAsync(statusUrl)).RootElement;
        Assert.True(final.GetProperty("finished").GetBoolean());
        await Post(admin, "/admin/members/" + account.Id, rolePath, ("role", "user"));
        Assert.Equal(HttpStatusCode.Redirect, (await staff.GetAsync(path)).StatusCode);
    }

    [Fact]
    public void CheckIn_OpensHalfAnHourBeforeMeeting_AndStaysOpenUntilFinished()
    {
        var start = DateTime.UtcNow.Date.AddHours(8);
        var meeting = start.AddMinutes(-15);
        var ev = new Event { StartDate = start, MeetingDate = meeting, EndDate = start.AddHours(1),
            Itinerary = ["Gate"] };
        Assert.False(ev.CanCheckIn(meeting.AddMinutes(-31)));
        Assert.True(ev.CanCheckIn(meeting.AddMinutes(-30)));
        Assert.True(ev.CanCheckIn(start)); // Late arrivals.
        Assert.True(ev.CanCheckIn(ev.EndDate.AddDays(1))); // Nobody has finished it yet.
        ev.FinishedAt = start;
        Assert.False(ev.CanCheckIn(start));
    }

    [Fact]
    public void Finish_OpensAtTheStartAndHappensOnce()
    {
        var ev = new Event { StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddHours(1) };
        Assert.False(ev.CanFinish(ev.StartDate.AddSeconds(-1)));
        Assert.True(ev.CanFinish(ev.StartDate));
        Assert.False(ev.HasEnded(ev.StartDate));
        ev.FinishedAt = ev.StartDate;
        Assert.False(ev.CanFinish(ev.EndDate));
        Assert.True(ev.HasEnded(ev.StartDate));
    }

    // A programme with one registered person, run by a new coordinator who is already logged in.
    private async Task<(Event Programme, EventInterest Person, HttpClient Coordinator)> ProgrammeAsync(DateTime start)
    {
        var email = UniqueEmail("lead");
        (await RegisterAsync(email)).EnsureSuccessStatusCode();
        var account = await _db.Users.FindOneAndUpdateAsync(u => u.Email == email,
            Builders<User>.Update.Set(u => u.Role, DomainContracts.CoordinatorRole));
        var coordinator = _factory.NewPeer();
        start = new DateTime(start.Ticks - start.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc); // As MongoDB stores it.
        await Http.LoginAsync(coordinator, email, "Password123");
        var ev = new Event
        {
            Title = "Gate walk", Slug = Guid.NewGuid().ToString("N"), Venue = "Gate", CoordinatorId = account.Id,
            StartDate = start, EndDate = start.AddHours(1), Itinerary = ["Gate"]
        };
        await _db.Events.InsertOneAsync(ev);
        var person = new EventInterest { EventId = ev.Id, UserId = await TestMemberIdAsync() };
        await _db.Interests.InsertOneAsync(person);
        return (ev, person, coordinator);
    }

    [Fact]
    public async Task CheckIn_StillWorksAfterSomebodyElseRegisters()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(20));
        using var _ = coordinator;
        var path = "/coordinator/" + ev.Id;
        var token = await Http.TokenAsync(coordinator, path);
        // The programme changes while the coordinator's page is open.
        var other = new EventsService(_db, TimeProvider.System);
        Assert.Equal(Outcome.Success, (await other.SetInterest(ev.Slug, new User().Id, true, ev.StartDate, ev.StartDate, ev.AttendanceVersion)).Outcome);
        Task<HttpResponseMessage> Set(string present) => coordinator.PostAsync(path + "/attendance", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["registration"] = person.Id, ["present"] = present }));
        async Task<DateTime?> Arrived() => (await _db.Interests.Find(i => i.Id == person.Id).SingleAsync()).CheckedInAt;

        await Set("true");
        var first = await Arrived();
        Assert.NotNull(first);
        await Set("true");
        Assert.Equal(first, await Arrived());
        await Set("false");
        Assert.Null(await Arrived());
    }

    [Fact]
    public async Task Finish_WaitsForTheStart_AndAnAdminCanDoIt()
    {
        var admin = await _factory.AdminAsync();
        var (early, _, first) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(10));
        using var a = first;
        await Post(first, "/coordinator/" + early.Id, $"/coordinator/{early.Id}/finish");
        Assert.Null((await _db.Events.Find(e => e.Id == early.Id).SingleAsync()).FinishedAt);

        // The coordinator never came: the published end is long past and nobody was checked in.
        var (late, person, second) = await ProgrammeAsync(DateTime.UtcNow.AddDays(-1));
        using var b = second;
        var path = "/coordinator/" + late.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await Post(first, "/coordinator", path + "/finish")).StatusCode);
        await Post(admin, path, path + "/finish");
        Assert.NotNull((await _db.Events.Find(e => e.Id == late.Id).SingleAsync()).FinishedAt);

        // Finished means closed, for attendance, editing and deleting alike.
        await Post(second, "/coordinator", path + "/attendance", ("registration", person.Id), ("present", "true"));
        Assert.Null((await _db.Interests.Find(i => i.Id == person.Id).SingleAsync()).CheckedInAt);
        var list = await admin.GetStringAsync("/admin/events");
        Assert.DoesNotContain($"/admin/events/{late.Id}/edit", list);
        Assert.DoesNotContain($"/admin/events/{late.Id}/delete", list);
        Assert.Contains($"/admin/events/{early.Id}/edit", list);
        var revision = (await _db.Events.Find(e => e.Id == late.Id).SingleAsync()).Revision;
        await Post(admin, "/admin/events", $"/admin/events/{late.Id}/delete", ("revision", revision.ToString()));
        Assert.True(await _db.Events.Find(e => e.Id == late.Id).AnyAsync());
    }

    [Fact]
    public async Task Cancel_TellsTheMembers_AndClosesTheProgramme()
    {
        var admin = await _factory.AdminAsync();
        var member = await _factory.MemberAsync();
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(20));
        using var _c = coordinator;
        var path = "/coordinator/" + ev.Id;
        Task<Event> State() => _db.Events.Find(e => e.Id == ev.Id).SingleAsync();

        // Members registered, so it cannot simply disappear, and only an admin can cancel, with a reason.
        Assert.DoesNotContain($"/admin/events/{ev.Id}/delete", await admin.GetStringAsync("/admin/events"));
        await Post(admin, "/admin/events", $"/admin/events/{ev.Id}/delete", ("revision", (await State()).Version.ToString()));
        await Post(coordinator, path, path + "/cancel", ("reason", "I would rather stay home"));
        await Post(admin, path, path + "/cancel", ("reason", "  no  "));
        await Post(admin, path, path + "/cancel", ("reason", new string('x', ProgrammeOperations.MaxReason + 1)));
        Assert.Null((await State()).CancelledAt);
        await Post(admin, path, path + "/cancel", ("reason", " The gate is closed\r\nfor repairs. "));
        var cancelled = await State();
        Assert.NotNull(cancelled.CancelReason);
        Assert.Equal("The gate is closed for repairs.", cancelled.CancelReason);
        Assert.Equal(ev.AttendanceVersion + 1, cancelled.AttendanceVersion);

        // The page, the full list and the account say so. The upcoming list drops it.
        var page = Json(await member.GetStringAsync("/api/v1/events/" + ev.Slug)).RootElement;
        Assert.True(page.GetProperty("cancelled").GetBoolean());
        Assert.Equal(cancelled.CancelReason, page.GetProperty("cancelReason").GetString());
        Assert.Contains(cancelled.CancelReason, await member.GetStringAsync("/api/v1/account"));
        Assert.Contains(ev.Slug, await _client.GetStringAsync("/api/v1/events?all=true"));
        Assert.DoesNotContain(ev.Slug, await _client.GetStringAsync("/api/v1/events"));
        Assert.Contains("Cancelled", await coordinator.GetStringAsync("/coordinator"));
        Assert.DoesNotContain($"/admin/events/{ev.Id}/edit", await admin.GetStringAsync("/admin/events"));

        // Nothing about it can change any more.
        var visitor = new EventsService(_db, TimeProvider.System);
        foreach (var interested in new[] { true, false })
            Assert.Equal(Outcome.Invalid, (await visitor.SetInterest(ev.Slug, person.UserId, interested, ev.StartDate, ev.StartDate, cancelled.AttendanceVersion)).Outcome);
        await Post(coordinator, "/coordinator", path + "/attendance", ("registration", person.Id), ("present", "true"));
        await Post(admin, "/admin/events", path + "/finish");
        await Post(admin, "/admin/events", path + "/cancel", ("reason", "Another reason"));
        Assert.Null((await _db.Interests.Find(i => i.Id == person.Id).SingleAsync()).CheckedInAt);
        Assert.Equal(cancelled.Revision, (await State()).Revision);

        // What has already taken place cannot be cancelled.
        var (held, _, other) = await ProgrammeAsync(DateTime.UtcNow.AddDays(-1));
        using var _o = other;
        await Post(admin, "/coordinator/" + held.Id, $"/coordinator/{held.Id}/cancel", ("reason", "Too late for this"));
        Assert.Null((await _db.Events.Find(e => e.Id == held.Id).SingleAsync()).CancelledAt);
    }

    [Fact]
    public async Task EndedButNotFinished_ReminderShowsUntilSomebodyFinishesIt()
    {
        var admin = await _factory.AdminAsync();
        var (ev, _, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(-1));
        using var _c = coordinator;
        async Task<bool> Reminded() => (await admin.GetStringAsync("/admin")).Contains($"/coordinator/{ev.Id}", StringComparison.Ordinal);
        Assert.True(await Reminded());
        Assert.Contains("Ended, finish it", await coordinator.GetStringAsync("/coordinator"));
        await Post(coordinator, "/coordinator/" + ev.Id, $"/coordinator/{ev.Id}/finish");
        Assert.False(await Reminded());
        Assert.DoesNotContain("Ended, finish it", await coordinator.GetStringAsync("/coordinator"));
    }

    [Fact]
    public async Task LockedCoordinator_LeavesTheProgrammeFreeForAnother()
    {
        var admin = await _factory.AdminAsync();
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(2));
        using var _c = coordinator;
        var id = ev.CoordinatorId!;
        await Post(admin, "/admin/members/" + id, $"/admin/members/{id}/lock", ("reason", "Left the team"));
        Assert.Null((await _db.Events.Find(e => e.Id == ev.Id).SingleAsync()).CoordinatorId);
        var desk = "/coordinator/" + ev.Id;
        Assert.DoesNotContain(id, await admin.GetStringAsync(desk));
        await Post(admin, desk, desk + "/assign", ("coordinator", id));
        Assert.Null((await _db.Events.Find(e => e.Id == ev.Id).SingleAsync()).CoordinatorId);
        // A locked member stays on the list, with a mark.
        await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = id });
        Assert.Contains("account locked", await admin.GetStringAsync(desk));
        // Unlocking removes the field instead of emptying it.
        await Post(admin, "/admin/members/" + id, $"/admin/members/{id}/unlock");
        Assert.Null((await _db.Users.Find(u => u.Id == id).SingleAsync()).LockedAt);
        Assert.DoesNotContain("account locked", await admin.GetStringAsync(desk));
        Assert.NotNull(person);
    }

    [Fact]
    public async Task News_IsShownToTheCoordinatorUntilTheyHaveSeenIt()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(2));
        using var _c = coordinator;
        async Task<bool> News() => (await coordinator.GetFromJsonAsync<JsonElement>("/api/v1/auth/me")).GetProperty("hasNews").GetBoolean();
        var admin = await _factory.AdminAsync();
        Assert.True(await News());
        Assert.Contains("not opened it yet", await admin.GetStringAsync("/coordinator/" + ev.Id));
        var first = await coordinator.GetStringAsync("/coordinator/" + ev.Id);
        Assert.DoesNotContain("new-mark", first);
        Assert.False(await News());
        Assert.DoesNotContain("not opened it yet", await admin.GetStringAsync("/coordinator/" + ev.Id));

        await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = (await _db.Users.Find(u => u.Id != person.UserId).FirstAsync()).Id });
        Assert.True(await News());
        Assert.Contains("1 new", await coordinator.GetStringAsync("/coordinator"));
        // An open page asks again with the start of its visit and keeps the mark. The next visit no longer has it.
        var before = DateTime.UtcNow.AddMinutes(-1).ToString("O");
        for (var i = 0; i < 2; i++)
        {
            using var again = new HttpRequestMessage(HttpMethod.Get, "/coordinator/" + ev.Id);
            again.Headers.Add("X-Visit", before);
            Assert.Contains("new-mark", await (await coordinator.SendAsync(again)).Content.ReadAsStringAsync());
        }
        Assert.False(await News());
        Assert.DoesNotContain("new-mark", await coordinator.GetStringAsync("/coordinator/" + ev.Id));
    }

    [Fact]
    public async Task Handover_TellsTheFormerCoordinatorWhoLeadsNow()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(-5));
        using var _c = coordinator;
        var path = "/coordinator/" + ev.Id;
        var token = await Http.TokenAsync(coordinator, path);
        var next = new User { Name = "Next Leader", Email = UniqueEmail("next"), Role = DomainContracts.CoordinatorRole };
        await _db.Users.InsertOneAsync(next);
        await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = next.Id });
        await Post(await _factory.AdminAsync(), path, path + "/assign", ("coordinator", next.Id));
        // Their page was still open.
        var late = await coordinator.PostAsync(path + "/attendance", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = token, ["registration"] = person.Id, ["present"] = "true" }));
        Assert.Equal("/coordinator", late.Headers.Location?.OriginalString);
        var list = await coordinator.GetStringAsync("/coordinator");
        Assert.Contains("This programme now has another coordinator.", list);
        Assert.Contains("Now with Next Leader", list);
        Assert.Equal(0, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id && i.UserId == next.Id));
        var programmes = new EventsService(_db, TimeProvider.System);
        async Task<bool> Staff(string id, bool admin = false) =>
            JsonSerializer.SerializeToElement((await programmes.GetInterest(ev.Slug, id, admin)).Value).GetProperty("staff").GetBoolean();
        Assert.True(await Staff(next.Id));
        Assert.True(await Staff(person.UserId, admin: true));
        Assert.False(await Staff(person.UserId));
        Assert.Null((await _db.Interests.Find(i => i.Id == person.Id).SingleAsync()).CheckedInAt);
    }

    [Fact]
    public async Task Admin_ChecksInForAnAbsentCoordinator_AndReopensAProgrammeFinishedByMistake()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(-5));
        using var _c = coordinator;
        var admin = await _factory.AdminAsync();
        var path = "/coordinator/" + ev.Id;
        async Task<DateTime?> CheckedIn() => (await _db.Interests.Find(i => i.Id == person.Id).SingleAsync()).CheckedInAt;
        await Post(coordinator, path, path + "/finish");
        await Post(admin, path, path + "/attendance", ("registration", person.Id), ("present", "true"));
        Assert.Null(await CheckedIn());
        Assert.DoesNotContain("Reopen programme", await coordinator.GetStringAsync(path));
        await Post(coordinator, path, path + "/reopen");
        Assert.True((await _db.Events.Find(e => e.Id == ev.Id).SingleAsync()).Finished);

        await Post(admin, path, path + "/reopen");
        Assert.False((await _db.Events.Find(e => e.Id == ev.Id).SingleAsync()).Finished);
        await Post(admin, path, path + "/attendance", ("registration", person.Id), ("present", "true"));
        Assert.NotNull(await CheckedIn());
    }

    [Fact]
    public async Task Member_SeesTheCoordinatorAndWhatStaffDid()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(2));
        using var _c = coordinator;
        var member = await _factory.MemberAsync();
        Assert.Equal(await TestMemberIdAsync(), person.UserId);
        Task<JsonElement> Read(string path) => member.GetFromJsonAsync<JsonElement>("/api/v1/" + path);
        var lead = (await _db.Users.Find(u => u.Id == ev.CoordinatorId || u.Role == DomainContracts.CoordinatorRole).ToListAsync()).Select(u => u.Name);
        var account = await Read("account");
        Assert.Contains(account.GetProperty("coordinators").GetProperty(ev.Id).GetString()!, lead);
        Assert.NotNull((await Read($"events/{ev.Slug}/interest")).GetProperty("coordinator").GetString());
        Assert.DoesNotContain("coordinator", await _client.GetStringAsync("/api/v1/events/" + ev.Slug));
        Assert.False((await Read("auth/me")).GetProperty("hasNews").GetBoolean());

        var query = new MemberQuery { UserId = person.UserId, Subject = "Tickets", Message = "Do I need one?" };
        await _db.Queries.InsertOneAsync(query);
        var admin = await _factory.AdminAsync();
        var mailCount = _factory.Mail.Messages.Count;
        await Post(admin, "/admin/queries", $"/admin/queries/{query.Id}/reply", ("reply", "No ticket is needed."), ("revision", "0"));
        var recipient = (await _db.Users.Find(u => u.Id == query.UserId).SingleAsync()).Email;
        var notification = Assert.Single(_factory.Mail.Messages.Skip(mailCount), m => m.To == recipient && m.Subject.Contains("A reply is ready"));
        Assert.Contains("/account", notification.Body);
        Assert.DoesNotContain(query.Subject, notification.Subject + notification.Body);
        Assert.DoesNotContain("No ticket is needed.", notification.Body);
        await Post(admin, "/coordinator/" + ev.Id, $"/coordinator/{ev.Id}/cancel", ("reason", "The path is flooded."));
        Assert.Contains("Account not opened since reply", await admin.GetStringAsync("/admin/queries"));
        Assert.True((await Read("auth/me")).GetProperty("hasNews").GetBoolean());

        account = await Read("account");
        string[] Fresh(JsonElement page) => [.. page.GetProperty("fresh").EnumerateArray().Select(id => id.GetString()!)];
        Assert.Contains(query.Id, Fresh(account));
        Assert.Contains(ev.Id, Fresh(account));
        // The open page keeps its marks, the menu and the next visit do not.
        Assert.Contains(query.Id, Fresh(await Read("account?since=" + Uri.EscapeDataString(account.GetProperty("seenAt").GetString()!))));
        Assert.False((await Read("auth/me")).GetProperty("hasNews").GetBoolean());
        Assert.Empty(Fresh(await Read("account")));
        Assert.Contains("Account opened after this reply", await admin.GetStringAsync("/admin/queries"));
    }

    [Fact]
    public async Task Withdrawal_StaysOnTheCoordinatorsPage_UntilTheMemberRegistersAgain()
    {
        var (ev, person, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(2));
        using var _c = coordinator;
        var visitor = new EventsService(_db, TimeProvider.System);
        async Task<bool> Withdrew(bool interested)
        {
            Assert.Equal(Outcome.Success, (await visitor.SetInterest(ev.Slug, person.UserId, interested, ev.StartDate, ev.StartDate, 0)).Outcome);
            return WebUtility.HtmlDecode(await coordinator.GetStringAsync("/coordinator/" + ev.Id)).Contains("<h2>Withdrew</h2>", StringComparison.Ordinal);
        }
        Assert.True(await Withdrew(false));
        Assert.True(await Withdrew(false));
        Assert.Equal(0, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));
        Assert.DoesNotContain("ithdraw", await _client.GetStringAsync("/api/v1/events/" + ev.Slug));
        Assert.False(await Withdrew(true));
    }

    [Fact]
    public async Task Register_IsForMembers_NotForThePeopleWhoRunIt()
    {
        var admin = await _factory.AdminAsync();
        var (ev, _, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddDays(2));
        using var _c = coordinator;
        foreach (var client in new[] { admin, coordinator })
        {
            var answer = await client.PostAsJsonAsync($"/api/v1/events/{ev.Slug}/interest",
                new { interested = true, startDate = ev.StartDate, registrationClosesAt = ev.StartDate, attendanceVersion = 0 });
            Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        }
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));
    }

    [Fact]
    public async Task ChangedRole_IsSaidOnce_OnTheFirstPage()
    {
        var admin = await _factory.AdminAsync();
        var email = UniqueEmail("role");
        (await RegisterAsync(email)).EnsureSuccessStatusCode();
        var id = (await _db.Users.Find(u => u.Email == email).SingleAsync()).Id;
        async Task<HttpClient> As(string role)
        {
            Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "/admin/members/" + id, $"/admin/members/{id}/role", ("role", role))).StatusCode);
            var client = _factory.NewPeer();
            (await Http.LoginAsync(client, email, "Password123")).EnsureSuccessStatusCode();
            return client;
        }
        async Task<bool> Ended(HttpClient client, string query = "") =>
            JsonDocument.Parse(await client.GetStringAsync("/api/v1/account" + query)).RootElement.GetProperty("coordinatorEnded").GetBoolean();

        Assert.False(await Ended(_client));
        using var coordinator = await As("coordinator");
        Assert.False(await Ended(coordinator));
        Assert.Contains("You are now a coordinator.", await coordinator.GetStringAsync("/coordinator"));
        Assert.DoesNotContain("You are now a coordinator.", await coordinator.GetStringAsync("/coordinator"));

        using var member = await As("user");
        var visit = DateTime.UtcNow.AddMinutes(-1).ToString("O");
        Assert.True(await Ended(member));
        Assert.True(await Ended(member, "?since=" + Uri.EscapeDataString(visit))); // the page stays open
        Assert.False(await Ended(member));
    }

    [Fact]
    public async Task FinishedEarly_LeavesTheUpcomingList()
    {
        var (ev, _, coordinator) = await ProgrammeAsync(DateTime.UtcNow.AddMinutes(-5));
        using var _c = coordinator;
        Assert.Contains(ev.Slug, await _client.GetStringAsync("/api/v1/events"));
        await Post(coordinator, "/coordinator/" + ev.Id, $"/coordinator/{ev.Id}/finish");
        Assert.DoesNotContain(ev.Slug, await _client.GetStringAsync("/api/v1/events"));
        var one = JsonDocument.Parse(await _client.GetStringAsync("/api/v1/events/" + ev.Slug)).RootElement;
        Assert.True(one.GetProperty("finished").GetBoolean());
        Assert.Contains(ev.Slug, await _client.GetStringAsync("/api/v1/events?all=true"));
    }
}
