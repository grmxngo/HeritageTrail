using System.Net;
using System.Net.Http.Json;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class MemberQueryTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task ReadQuery_AdminReply_ShowsResponseToMember()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", JsonContent.Create(new { subject = "Opening hours", message = "When does Angkor open on Mondays?", operationId = Guid.NewGuid() }));

        var query = await _db.Queries.Find(q => q.Subject == "Opening hours").FirstOrDefaultAsync();
        Assert.NotNull(query);

        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var earlier = _factory.Mail.Messages.Count;
        var adminToken = await Http.TokenAsync(_client, "/admin/queries");
        await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = adminToken,
            ["revision"] = "0",
            ["reply"] = "Angkor opens daily at 07:30."
        }));

        // Replaying a stale reply must neither overwrite the text nor email it to the member.
        var draft = "Second answer " + Guid.NewGuid();
        var stale = await _client.PostAsync($"/admin/queries/{query.Id}/reply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = adminToken, ["reply"] = draft, ["revision"] = "0"
        }));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains(draft, await stale.BodyAsync());

        var updated = await _db.Queries.Find(q => q.Id == query.Id).FirstOrDefaultAsync();
        Assert.Equal("Answered", updated?.Status);
        Assert.Contains("Angkor opens daily", updated?.Reply);
        var notice = Assert.Single(_factory.Mail.Messages.Skip(earlier), m => m.To == TestAppFactory.MemberEmail);
        Assert.Contains("/account", notice.Body);
        Assert.DoesNotContain("Opening hours", notice.Subject + notice.Body);
        Assert.DoesNotContain("Angkor opens daily", notice.Body);
        Assert.DoesNotContain(draft, notice.Body);

        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var account = await _client.GetStringAsync("/api/v1/account");
        Assert.Contains("Angkor opens daily", account);
    }

    [Fact]
    public async Task Reply_EmptyText_KeepsQueryOpen()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        await _client.PostAsync("/api/v1/account/queries", JsonContent.Create(new { subject = "Silent reply", message = "Will this stay open?", operationId = Guid.NewGuid() }));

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
    public async Task CreateQuery_SignedInMember_SavesQuestion()
    {
        var email = UniqueEmail("asker");
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync(email)).StatusCode);

        // A subject no other test uses, so the query can be told apart from every other member's.
        const string subject = "Parking near the west gate";
        var sent = await _client.PostAsync("/api/v1/account/queries", JsonContent.Create(new { subject = subject, message = "Is there parking near the west gate?", operationId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        var account = Json(await _client.GetStringAsync("/api/v1/account")).RootElement;
        var queries = account.GetProperty("queries").EnumerateArray().Select(query => query.GetProperty("subject").GetString()).ToList();
        Assert.Contains(subject, queries);
    }
}
