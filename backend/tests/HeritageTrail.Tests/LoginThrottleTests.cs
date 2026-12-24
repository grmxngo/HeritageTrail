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

    [Fact]
    public async Task Login_TooManyFailures_RefusesEvenTheCorrectPasswordOnBothForms()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        // Every attempt must come from the same address.
        using var client = _factory.NewClient();
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) await Http.LoginAsync(client, email, "Wrong-password");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Http.LoginAsync(client, email, "Password123")).StatusCode);
        var api = await client.PostAsync("/api/v1/auth/login", new StringContent(
            $"{{\"email\":\"{email}\",\"password\":\"Password123\"}}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.TooManyRequests, api.StatusCode);
    }
}
