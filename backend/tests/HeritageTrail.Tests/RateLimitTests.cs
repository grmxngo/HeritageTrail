using System.Net;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class RateLimitTests(TestAppFactory factory)
{
    [Fact]
    public async Task TrustedGatewaySeparatesVisitorsButAnotherPrivatePeerCannotChooseAnAddress()
    {
        using var app = factory.WithWebHostBuilder(b => b.UseSetting("HT_TRUSTED_PROXY", "172.29.241.2"));
        async Task<int> Send(string peer, string visitor)
        {
            var response = await app.Server.SendAsync(ctx =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse(peer);
                ctx.Request.Method = "POST";
                ctx.Request.Path = "/api/v1/account/queries";
                ctx.Request.Headers["X-Forwarded-For"] = visitor;
            });
            return response.Response.StatusCode;
        }

        foreach (var peer in new[] { "::ffff:172.29.241.2", "172.29.241.3" })
        {
            for (var i = 0; i < 100; i++)
                Assert.NotEqual(429, await Send(peer, "203.0.113.5"));
            Assert.Equal(429, await Send(peer, "203.0.113.5"));
            var second = await Send(peer, "203.0.113.6");
            if (peer.EndsWith(".2")) Assert.NotEqual(429, second);
            else Assert.Equal(429, second);
        }
    }

    // TestServer sets the transport peer, which a real browser cannot set.
    // Use distinct test addresses so other integration tests retain their own budgets.
    [Fact]
    public async Task RateLimit_ConcurrentRequests_SharesSeparateReadAndWriteBudgetsPerPeer()
    {
        var peer = IPAddress.Parse("192.0.2.71");
        var other = IPAddress.Parse("192.0.2.72");
        async Task<int> Send(int index, IPAddress ip, string method)
        {
            var context = await factory.Server.SendAsync(ctx =>
            {
                ctx.Connection.RemoteIpAddress = index % 2 == 0 ? ip : ip.MapToIPv6();
                ctx.Request.Method = method;
                ctx.Request.Path = method == "POST" ? "/api/v1/account/queries" : "/api/v1/auth/me";
                ctx.Request.Headers["X-Forwarded-For"] = $"198.51.100.{index % 250 + 1}";
                ctx.Request.Headers["X-Real-IP"] = other.ToString();
            });
            if (context.Response.StatusCode == 429)
            {
                Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
                Assert.InRange(int.Parse(context.Response.Headers.RetryAfter.ToString()), 1, 60);
            }
            return context.Response.StatusCode;
        }

        var reads = Task.WhenAll(Enumerable.Range(0, 620).Select(i =>
            Send(i, peer, i % 3 == 0 ? "HEAD" : "GET")));
        var writes = Task.WhenAll(Enumerable.Range(0, 110).Select(i => Send(i, peer, "POST")));
        await Task.WhenAll(reads, writes);
        Assert.Equal(20, (await reads).Count(code => code == 429));
        Assert.Equal(10, (await writes).Count(code => code == 429));
        Assert.Equal(429, await Send(1, peer, "GET"));
        Assert.Equal(429, await Send(0, peer, "POST"));
        Assert.Equal(401, await Send(0, other, "GET"));
        Assert.Equal(401, await Send(1, other, "POST"));
    }
}
