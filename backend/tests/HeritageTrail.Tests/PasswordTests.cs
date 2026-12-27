using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using HeritageTrail.Web.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>Setting a password through the link in a "forgot password" mail.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class PasswordTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string Old = "Password123", New = "Another-Pass-456";

    private static Task<HttpResponseMessage> Reset(HttpClient client, string code, string password = New) =>
        client.PostAsJsonAsync("/api/v1/auth/reset-password", new { code, password });

    private static async Task<HttpStatusCode> Login(HttpClient client, string email, string password) =>
        (await HttpApi.LoginAsync(client, email, password)).StatusCode;

    private static async Task<HttpStatusCode> Me(HttpClient client) => (await client.GetAsync("/api/v1/auth/me")).StatusCode;

    // A service of its own, so that the limit per network address does not depend on the order of the tests.
    private PasswordService Service(IEmailSender? mail = null, TimeProvider? clock = null) => new(
        _db, mail ?? _factory.Mail, _factory.Services.GetRequiredService<EnvironmentConfig>(),
        clock ?? TimeProvider.System, NullLogger<PasswordService>.Instance);

    // The mail is sent in the background.
    private async Task<string> CodeFor(string email)
    {
        for (var i = 0; i < 100; i++)
        {
            var body = _factory.Mail.Messages.LastOrDefault(m => m.To == email).Body;
            if (body is not null) return body.Split("/reset-password#")[1][..64];
            await Task.Delay(50);
        }
        throw new TimeoutException("No mail was sent.");
    }

    [Fact]
    public async Task Link_SetsPasswordOnceAndEndsOldSessions()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        await Service().SendLinkAsync(email.ToUpperInvariant());
        var code = await CodeFor(email);
        // The database holds only a hash of the code.
        Assert.False(string.Equals(code, (await _db.Users.Find(u => u.Email == email).SingleAsync()).ResetTokenHash, StringComparison.OrdinalIgnoreCase));

        using var visitor = _factory.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await Reset(visitor, code)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Me(visitor));
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(_client));

        var again = await Reset(visitor, code, "Third-Pass-789");
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("already used", await again.BodyAsync());
        Assert.Equal(HttpStatusCode.OK, await Login(visitor, email, New));
    }

    [Fact]
    public async Task Link_AfterAnHour_NoLongerWorks()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        await Service().SendLinkAsync(email);
        var code = await CodeFor(email);
        var sent = DateTime.UtcNow - PasswordService.LinkLifetime - TimeSpan.FromSeconds(1);
        await _db.Users.UpdateOneAsync(u => u.Email == email, Builders<User>.Update.Set(u => u.ResetSentAt, sent));
        Assert.Equal(HttpStatusCode.BadRequest, (await Reset(_client, code)).StatusCode);
    }

    [Fact]
    public async Task Link_AskedTwice_SendsOneMail()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        await Task.WhenAll(Service().SendLinkAsync(email), Service().SendLinkAsync(email));
        await CodeFor(email);
        await Task.Delay(200);
        Assert.Single(_factory.Mail.Messages, m => m.To == email);
    }

    [Fact]
    public async Task Forgot_KnownAndUnknownAddress_GetTheSameAnswer()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        var known = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var stranger = UniqueEmail("stranger");
        var unknown = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = stranger });
        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.BodyAsync(), await unknown.BodyAsync());
        await CodeFor(email);
        Assert.DoesNotContain(_factory.Mail.Messages, m => m.To == stranger);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-address")]
    [InlineData("a@b.test\r\nBcc: c@d.test")]
    public async Task Forgot_InvalidAddress_IsRefused(string email) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email })).StatusCode);

    [Theory]
    [InlineData("")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task Reset_UnknownCode_IsRefused(string code) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Reset(_client, code)).StatusCode);

    [Fact]
    public async Task FailedMail_LetsTheMemberAskAgain()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        Assert.False(Service(new GmailEmailSender(null)).MailConfigured);
        _factory.Mail.FailNext[email] = new DeliveryRejectedException("Refused");
        await Service().SendLinkAsync(email);
        for (var i = 0; i < 100; i++)
        {
            var user = await _db.Users.Find(u => u.Email == email).SingleAsync();
            if (!_factory.Mail.FailNext.ContainsKey(email) && user.ResetSentAt is null)
            {
                Assert.Null(user.ResetTokenHash);
                await Service().SendLinkAsync(email);
                await CodeFor(email);
                return;
            }
            await Task.Delay(50);
        }
        Assert.Fail("The failed link still blocks a new one.");
    }

    [Fact]
    public async Task UncertainSubmission_KeepsDeliveredLinkAndDoesNotAutomaticallyResend()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        _factory.Mail.FailNext[email] = new TimeoutException();
        await Service().SendLinkAsync(email);
        var code = await CodeFor(email);
        await Service().SendLinkAsync(email);
        Assert.Null((await _db.Users.Find(u => u.Email == email).SingleAsync()).ResetRequestedAt);
        Assert.NotNull(await Service().ResetAsync(code, New));
        Assert.Single(_factory.Mail.Messages, m => m.To == email);
    }

    [Fact]
    public async Task ChangedPassword_CancelsOutstandingLinkAndPendingRequest()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        await Service().SendLinkAsync(email);
        var code = await CodeFor(email);
        var user = await _db.Users.Find(u => u.Email == email).SingleAsync();
        await _db.Users.UpdateOneAsync(u => u.Id == user.Id,
            Builders<User>.Update.Set(u => u.ResetRequestedAt, DateTime.UtcNow.AddMinutes(-6)));
        var auth = _factory.Services.GetRequiredService<AuthService>();
        var changed = await auth.ChangePasswordAsync(user, New);
        Assert.NotNull(changed);
        Assert.Null(changed.ResetRequestedAt);
        Assert.Null(changed.ResetSentAt);
        Assert.Null(await Service().ResetAsync(code, Old));
    }

    [Fact]
    public async Task DeletedAccount_EndsItsSession()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        await _db.Users.DeleteOneAsync(u => u.Email == email);
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(_client));
    }
}
