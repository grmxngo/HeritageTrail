using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace HeritageTrail.Tests;

/// <summary>
/// HTTP clients for tests that send many requests. Each request comes from its own test address, so the
/// per-address limits stay switched on in the application but never decide these results. The limits themselves
/// are covered by RateLimitTests and LoginThrottleTests.
/// </summary>
public static class PeerClients
{
    private static int _next;
    private static readonly ConditionalWeakTable<TestAppFactory, ConcurrentDictionary<string, Task<HttpClient>>> Sessions = new();

    public static HttpClient NewPeer(this TestAppFactory factory)
    {
        var server = factory.Server.CreateHandler(context =>
        {
            var n = Interlocked.Increment(ref _next);
            context.Connection.RemoteIpAddress = new IPAddress([10, (byte)(n >> 16), (byte)(n >> 8), (byte)n]);
        });
        return new HttpClient(new CookieContainerHandler(new CookieContainer()) { InnerHandler = server })
        {
            BaseAddress = new Uri("http://localhost")
        };
    }

    /// <summary>One shared signed-in session per role. Do not sign out of it.</summary>
    public static Task<HttpClient> AdminAsync(this TestAppFactory factory) =>
        SessionAsync(factory, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);

    public static Task<HttpClient> MemberAsync(this TestAppFactory factory) =>
        SessionAsync(factory, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);

    private static Task<HttpClient> SessionAsync(TestAppFactory factory, string email, string password) =>
        Sessions.GetOrCreateValue(factory).GetOrAdd(email, async _ =>
        {
            var client = factory.NewPeer();
            using var response = await HttpApi.LoginAsync(client, email, password);
            response.EnsureSuccessStatusCode();
            return client;
        });
}
