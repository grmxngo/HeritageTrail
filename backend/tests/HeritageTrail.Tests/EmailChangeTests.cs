using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class EmailChangeTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string Root = "/api/v1/account/email/";
    private Task<HttpResponseMessage> Start(string email, string next, string password = "Password123") =>
        _client.PostAsJsonAsync(Root + "start", new { expectedEmail = email, newEmail = next, currentPassword = password });
    private Task<HttpResponseMessage> Confirm(string email, string next, string oldCode, string newCode) =>
        _client.PostAsJsonAsync(Root + "confirm", new { expectedEmail = email, newEmail = next, currentCode = oldCode, newCode });
    private string Code(string email) => _factory.Mail.Messages.Last(m => m.To == email).Body.Split("code: ")[1][..8];

    [Fact]
    public async Task OnlyBothMailboxesCanChangeLoginAndOtherSessionsEnd()
    {
        var email = UniqueEmail();
        var next = UniqueEmail();
        await RegisterAsync(email);
        using var second = _factory.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await HttpApi.LoginAsync(second, email, "Password123")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Start(email, next, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Start(email, email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Start(email, next)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Start(email, next)).StatusCode);
        var first = Code(email);
        var last = Code(next);
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, next, "abcdefgh", last)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, UniqueEmail(), first, last)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Confirm(email, next, first, last)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Confirm(email, next, first, last)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await HttpApi.LoginAsync(second, email, "Password123")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await HttpApi.LoginAsync(second, next, "Password123")).StatusCode);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("expire")]
    [InlineData("attempts")]
    [InlineData("password")]
    public async Task InvalidatedCodesCannotBeUsed(string reason)
    {
        var email = UniqueEmail();
        var next = UniqueEmail();
        await RegisterAsync(email);
        (await Start(email, next)).EnsureSuccessStatusCode();
        var old = Code(email);
        var fresh = Code(next);
        if (reason == "cancel") (await _client.PostAsJsonAsync(Root + "cancel", new { expectedEmail = email })).EnsureSuccessStatusCode();
        if (reason == "expire") await _db.Users.UpdateOneAsync(u => u.Email == email,
            Builders<User>.Update.Set(u => u.EmailChangeAt, DateTime.UtcNow.AddHours(-1)));
        if (reason == "attempts") for (int i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, next, old, "xxxxxxxx")).StatusCode);
        if (reason == "password") (await _client.PostAsJsonAsync("/api/v1/account/password",
            new { expectedEmail = email, currentPassword = "Password123", newPassword = "Another-pass-123" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, next, old, fresh)).StatusCode);
        Assert.True(await _db.Users.Find(u => u.Email == email).AnyAsync());
    }
}
