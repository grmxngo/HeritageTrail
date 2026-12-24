using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>The member pages of the admin, locking an account, and the profile that members edit themselves.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class MemberLockTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private async Task<User> MemberAsync(string? email = null)
    {
        email ??= UniqueEmail();
        await RegisterAsync(email);
        return await _db.Users.Find(u => u.Email == email).SingleAsync();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient admin, string memberId, string action, string? reason = null)
    {
        var token = await Http.TokenAsync(admin, "/admin/members/" + memberId);
        return await admin.PostAsync($"/admin/members/{memberId}/{action}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["reason"] = reason ?? ""
        }));
    }

    [Fact]
    public async Task Lock_EndsSession_ShowsReason_AndUnlockOpensAgain()
    {
        var member = await MemberAsync();
        var admin = await _factory.AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/auth/me")).StatusCode);

        await PostAsync(admin, member.Id, "lock", "Repeated abusive messages");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/auth/me")).StatusCode);
        using var visitor = _factory.NewClient();
        var refused = await HttpApi.LoginAsync(visitor, member.Email, "Password123");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("Repeated abusive messages", await refused.BodyAsync());

        await PostAsync(admin, member.Id, "unlock");
        Assert.Equal(HttpStatusCode.OK, (await HttpApi.LoginAsync(visitor, member.Email, "Password123")).StatusCode);
    }

    [Fact]
    public async Task LockedAccount_WrongPassword_DoesNotRevealTheLock()
    {
        var member = await MemberAsync();
        await PostAsync(await _factory.AdminAsync(), member.Id, "lock", "Private reason");
        using var visitor = _factory.NewClient();
        var refused = await HttpApi.LoginAsync(visitor, member.Email, "wrong-password");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.DoesNotContain("Private reason", await refused.BodyAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("long")]
    public async Task Lock_WithoutValidReason_ChangesNothing(string reason)
    {
        var member = await MemberAsync();
        await PostAsync(await _factory.AdminAsync(), member.Id, "lock", reason == "long" ? new string('x', 301) : reason);
        Assert.Null((await _db.Users.Find(u => u.Id == member.Id).SingleAsync()).LockedAt);
    }

    [Fact]
    public async Task Lock_Administrator_IsImpossible()
    {
        var admin = await _db.Users.Find(u => u.Role == DomainContracts.AdminRole).FirstAsync();
        var client = await _factory.AdminAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/members/" + admin.Id)).StatusCode);
        var token = await Http.TokenAsync(client, "/admin/contact/details");
        await client.PostAsync($"/admin/members/{admin.Id}/lock", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["reason"] = "test"
        }));
        Assert.Null((await _db.Users.Find(u => u.Id == admin.Id).SingleAsync()).LockedAt);
    }

    [Fact]
    public async Task StatusFilter_SeparatesLockedAndOpenAccounts()
    {
        var locked = await MemberAsync();
        var admin = await _factory.AdminAsync();
        await PostAsync(admin, locked.Id, "lock", "Filter test");
        Assert.Contains(locked.Id, await admin.GetStringAsync("/admin/members?status=locked"));
        Assert.DoesNotContain(locked.Id, await admin.GetStringAsync("/admin/members?status=open"));
        Assert.Contains(locked.Id, await admin.GetStringAsync("/admin/members?status=anything"));
    }

    [Fact]
    public async Task Profile_MemberEdits_StaffSee()
    {
        var member = await MemberAsync();
        var saved = await _client.PostAsJsonAsync("/api/v1/account/profile", new
        {
            expectedEmail = member.Email, profileVersion = member.ProfileVersion,
            name = "Changed Name", occupation = "Archivist", phone = "0901 234 567", address = "5 River Street", organization = "City Archive"
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var page = await (await _factory.AdminAsync()).GetStringAsync("/admin/members/" + member.Id);
        foreach (var text in new[] { "Changed Name", "Archivist", "0901 234 567", "5 River Street", "City Archive" })
            Assert.Contains(text, page);
    }

    [Fact]
    public async Task Dashboard_OpenQuery_LinksToIt()
    {
        var member = await MemberAsync();
        var query = new MemberQuery { UserId = member.Id, Subject = "Waiting question", Message = "Where?", CreatedAt = DateTime.UnixEpoch };
        await _db.Queries.InsertOneAsync(query);
        try
        {
            var page = await (await _factory.AdminAsync()).GetStringAsync("/admin");
            Assert.Contains("/admin/queries#query-" + query.Id, page);
        }
        finally { await _db.Queries.DeleteOneAsync(q => q.Id == query.Id); }
    }
}
