using System.Net;
using System.Text;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class MemberTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task AnonymousFollow_ReturnsJson401InsteadOfRedirect()
    {
        var response = await _client.PostAsync("/api/v1/events/temple-walk-angkor/interest",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Interest_Toggle_NeverDuplicates()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "temple-walk-angkor").FirstOrDefaultAsync();
        Assert.NotNull(ev);

        async Task<HttpResponseMessage> Toggle() =>
            await _client.PostAsync($"/api/v1/events/{ev.Slug}/interest", new StringContent("{}", Encoding.UTF8, "application/json"));

        // on
        var on = await Toggle();
        Assert.Contains("\"interested\":true", await on.BodyAsync());
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));

        // off (toggle removes)
        await Toggle();
        Assert.Equal(0, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));

        // on again — never more than one record
        await Toggle();
        Assert.Equal(1, await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id));
    }

    [Fact]
    public async Task Interest_PastEvent_IsRejected()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var ev = await _db.Events.Find(e => e.Slug == "ming-wall-walk").FirstOrDefaultAsync();
        Assert.NotNull(ev);

        var resp = await _client.PostAsync($"/api/v1/events/{ev.Slug}/interest",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var count = await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Query_AdminReply_IsVisibleToUser()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", new StringContent(
            "{\"subject\":\"Opening hours\",\"message\":\"When does Angkor open on Mondays?\"}",
            Encoding.UTF8, "application/json"));

        var query = await _db.Queries.Find(q => q.Subject == "Opening hours").FirstOrDefaultAsync();
        Assert.NotNull(query);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var adminToken = await Http.TokenAsync(_client, "/admin/queries");
        await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = adminToken,
            ["reply"] = "Angkor opens daily at 07:30."
        }));

        var updated = await _db.Queries.Find(q => q.Id == query.Id).FirstOrDefaultAsync();
        Assert.Equal("Answered", updated?.Status);
        Assert.Contains("Angkor opens daily", updated?.Reply);
        Assert.Contains(_factory.Mail.Messages, m => m.To == TestAppFactory.MemberEmail && m.Body.Contains("Angkor opens daily"));

        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var account = await _client.GetStringAsync("/api/v1/account");
        Assert.Contains("Angkor opens daily", account);
    }

    [Fact]
    public async Task Admin_ReplyWithoutText_KeepsTheQueryOpen()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", new StringContent(
            "{\"subject\":\"Silent reply\",\"message\":\"Will this stay open?\"}", Encoding.UTF8, "application/json"));

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var query = await _db.Queries.Find(q => q.Subject == "Silent reply").FirstOrDefaultAsync();
        Assert.NotNull(query);
        var token = await Http.TokenAsync(_client, "/admin/queries");
        var resp = await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["reply"] = ""
        }));

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("Write a reply", await _client.GetStringAsync("/admin/queries"));
        var after = await _db.Queries.Find(q => q.Id == query.Id).FirstOrDefaultAsync();
        Assert.Equal("Open", after?.Status);
        Assert.Null(after?.Reply);
    }

    [Fact]
    public async Task User_CanRaiseQuery_FromTheAccountApi()
    {
        var email = UniqueEmail("asker");
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync(email)).StatusCode);

        // A subject no other test uses, so the query can be told apart from every other member's.
        const string subject = "Parking near the west gate";
        var sent = await _client.PostAsync("/api/v1/account/queries", new StringContent(
            $"{{\"subject\":\"{subject}\",\"message\":\"Is there parking near the west gate?\"}}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        var account = Json(await _client.GetStringAsync("/api/v1/account")).RootElement;
        var queries = account.GetProperty("queries").EnumerateArray().Select(query => query.GetProperty("subject").GetString()).ToList();
        Assert.Contains(subject, queries);
    }
}
