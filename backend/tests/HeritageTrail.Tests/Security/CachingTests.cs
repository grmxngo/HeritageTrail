using System.Net;
using System.Net.Http.Headers;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>
/// What a browser or a proxy may keep. A page about a person must never be kept, public content must be asked for
/// again after every edit, and a failed answer must not outlive the failure.
/// </summary>
[Collection(nameof(IntegrationTest))]
public sealed class CachingTests(TestAppFactory factory, StorageHost host) : IntegrationTest(factory), IClassFixture<StorageHost>
{
    private const string Photo = "/images/sites/petra/img0.jpg";
    private const string Upload = "/images/uploads/0123456789abcdef0123456789abcdef.webp";

    // Otherwise the Back button shows the member list to the next person at the computer after logging out.
    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/sites")]
    [InlineData("/admin/sites/new")]
    [InlineData("/admin/locations")]
    [InlineData("/admin/events")]
    [InlineData("/admin/events/new")]
    [InlineData("/admin/gallery")]
    [InlineData("/admin/categories")]
    [InlineData("/admin/about")]
    [InlineData("/admin/contact")]
    [InlineData("/admin/contact/details")]
    [InlineData("/admin/queries")]
    [InlineData("/admin/members")]
    public async Task StaffPage_IsNeverStored(string path)
    {
        using var response = await (await _factory.AdminAsync()).GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, path);
    }

    [Fact]
    public async Task PageAboutOneMemberOrProgramme_IsNeverStored()
    {
        // A member of this test: other tests leave unfinished records on the shared one.
        var email = UniqueEmail();
        (await RegisterAsync(email)).EnsureSuccessStatusCode();
        var member = (await _db.Users.Find(u => u.Email == email).SingleAsync()).Id;
        var admin = await _factory.AdminAsync();
        var programme = await _db.Events.Find(e => e.Slug == "temple-walk-angkor").SingleAsync();
        foreach (var path in new[] { "/admin/members/" + member, $"/admin/events/{programme.Id}/interested", "/coordinator/" + programme.Id })
        {
            using var response = await admin.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {response.StatusCode} {response.Headers.Location}");
            Assert.True(response.Headers.CacheControl?.NoStore, path);
        }
    }

    [Theory]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/api/v1/account")]
    [InlineData("/api/v1/events/petra-by-night/interest")]
    public async Task PersonalAnswer_IsNeverStored(string path)
    {
        using var response = await (await _factory.MemberAsync()).GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, path);
    }

    // A stored "not signed in" would still be shown after logging in.
    [Fact]
    public async Task NotSignedIn_IsNeverStored()
    {
        using var guest = _factory.NewPeer();
        using var before = await guest.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, before.StatusCode);
        Assert.True(before.Headers.CacheControl?.NoStore);
        await HttpApi.LoginAsync(guest, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        using var after = await guest.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Theory]
    [MemberData(nameof(RouteAccessTests.PublicReads), MemberType = typeof(RouteAccessTests))]
    public async Task PublicAnswer_AllowsNoLifetime(string method, string path)
    {
        using var guest = _factory.NewPeer();
        using var response = await guest.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Null(response.Headers.CacheControl?.MaxAge);
        Assert.NotEqual(true, response.Headers.CacheControl?.Public);
        Assert.Null(response.Content.Headers.Expires);
    }

    [Fact]
    public async Task PublishedEdit_IsInTheNextAnswer()
    {
        using var guest = _factory.NewPeer();
        var ev = new Event
        {
            Title = "First title", Slug = "fresh-" + Guid.NewGuid().ToString("N"), Venue = "Gate", Itinerary = ["Gate"],
            StartDate = DateTime.UtcNow.AddDays(3), EndDate = DateTime.UtcNow.AddDays(3).AddHours(1)
        };
        await _db.Events.InsertOneAsync(ev);
        try
        {
            Assert.Contains("First title", await guest.GetStringAsync("/api/v1/events/" + ev.Slug));
            await _db.Events.UpdateOneAsync(e => e.Id == ev.Id, Builders<Event>.Update.Set(e => e.Title, "Second title"));
            Assert.Contains("Second title", await guest.GetStringAsync("/api/v1/events/" + ev.Slug));
            Assert.DoesNotContain("First title", await guest.GetStringAsync("/api/v1/events?all=true"));
        }
        finally { await _db.Events.DeleteOneAsync(e => e.Id == ev.Id); }
        using var gone = await guest.GetAsync("/api/v1/events/" + ev.Slug);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Theory]
    [InlineData(Photo, "public, max-age=86400")]
    [InlineData(Upload, "no-cache")]
    public async Task Photo_TheBrowserAlreadyHas_IsNotSentAgain(string path, string cache)
    {
        host.Objects.Answer = request =>
        {
            Assert.Equal("\"v1\"", request.Headers.IfNoneMatch.Single().Tag);
            var same = new HttpResponseMessage(HttpStatusCode.NotModified) { Content = new ByteArrayContent([]) };
            same.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            return same;
        };
        using var ask = new HttpRequestMessage(HttpMethod.Get, path);
        ask.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"v1\""));
        using var response = await host.Client(_factory).SendAsync(ask);
        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        Assert.Equal("\"v1\"", response.Headers.ETag!.Tag);
        Assert.Equal(cache, response.Headers.CacheControl!.ToString());
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    // A photo that failed once must appear as soon as storage is back.
    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Photo_StorageFailure_IsNotKept(HttpStatusCode failure)
    {
        host.Objects.Answer = _ => new HttpResponseMessage(failure) { Content = new ByteArrayContent([]) };
        using var response = await host.Client(_factory).GetAsync(Photo);
        Assert.False(response.IsSuccessStatusCode);
        Assert.Null(response.Headers.CacheControl?.MaxAge);
    }

    [Theory]
    [InlineData("/css/admin.css")]
    [InlineData("/js/admin.js")]
    public async Task StaffFile_IsCheckedOnEveryVisitAndSentOnlyWhenChanged(string path)
    {
        using var first = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl!.NoCache);
        using var ask = new HttpRequestMessage(HttpMethod.Get, path);
        ask.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var same = await _client.SendAsync(ask);
        Assert.Equal(HttpStatusCode.NotModified, same.StatusCode);
        using var old = new HttpRequestMessage(HttpMethod.Get, path);
        old.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"older-version\""));
        using var changed = await _client.SendAsync(old);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
    }
}
