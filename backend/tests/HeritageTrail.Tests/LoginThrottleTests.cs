using System.Net;
using HeritageTrail.Web.Application.Authentication;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class LoginThrottleTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Throttle_TenFailures_ClosesOnlyThatAccountAndAddressUntilWindowEnds()
    {
        var clock = new ManualClock();
        var throttle = new LoginThrottle(clock);
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) Assert.True(throttle.TryBegin("Staff@test.local", "192.0.2.1"));
        Assert.False(throttle.TryBegin(" staff@TEST.local ", "192.0.2.1"));
        Assert.True(throttle.TryBegin("staff@test.local", "192.0.2.2"));
        Assert.True(throttle.TryBegin("other@test.local", "192.0.2.1"));
        clock.Now += LoginThrottle.Window;
        Assert.True(throttle.TryBegin("staff@test.local", "192.0.2.1"));
    }

    [Fact]
    public void Throttle_CorrectPassword_ClearsEarlierFailures()
    {
        var throttle = new LoginThrottle(new ManualClock());
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) throttle.TryBegin("a@test.local", null);
        throttle.Succeeded("A@test.local", null);
        Assert.True(throttle.TryBegin("a@test.local", null));
    }

    // The web server writes the visitor's address in the header. From any other network the header is a claim.
    [Theory]
    [InlineData("127.0.0.1", "203.0.113.7", "203.0.113.7")]
    [InlineData("172.18.0.4", "::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:172.18.0.4", "2001:db8::7", "2001:db8::7")]
    [InlineData("127.0.0.1", null, "127.0.0.1")]
    [InlineData("127.0.0.1", "not an address", "127.0.0.1")]
    [InlineData("127.0.0.1", "203.0.113.7, 203.0.113.8", "127.0.0.1")]
    [InlineData("198.51.100.9", "203.0.113.7", "198.51.100.9")]
    [InlineData("172.32.0.1", "203.0.113.7", "172.32.0.1")]
    public void VisitorAddress_TrustsOnlyTheWebServer(string peer, string? header, string expected)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        if (header is not null) context.Request.Headers["X-Forwarded-For"] = header;
        Assert.Equal(expected, HeritageTrail.Web.Hosting.Authentication.VisitorAddress.Of(context));
    }

    [Fact]
    public async Task Login_TooManyFailures_RefusesEvenTheCorrectPassword()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        // Every attempt must come from the same address.
        using var client = _factory.NewClient();
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) await Http.LoginAsync(client, email, "Wrong-password");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Http.LoginAsync(client, email, "Password123")).StatusCode);
    }
}
