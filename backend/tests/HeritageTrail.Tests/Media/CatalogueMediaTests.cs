using System.Net;
using System.Net.Http.Headers;
using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>One web host whose object storage is replaced by a recorder. The storage network is never used.</summary>
public sealed class StorageHost : IDisposable
{
    internal sealed class Storage : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ => new(HttpStatusCode.NotFound);
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Last = request;
            return Task.FromResult(Answer(request));
        }
    }

    private WebApplicationFactory<Program>? _host;
    internal Storage Objects { get; } = new();

    public HttpClient Client(TestAppFactory factory) => (_host ??= factory.WithWebHostBuilder(builder =>
        builder.ConfigureServices(services => services.AddHttpClient("catalogue").ConfigurePrimaryHttpMessageHandler(() => Objects))))
        .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public void Dispose() => _host?.Dispose();
}

[Collection(nameof(IntegrationTest))]
public sealed class CatalogueMediaTests(TestAppFactory factory, StorageHost host) : IClassFixture<StorageHost>
{
    private const string Photo = "/images/sites/petra/img0.jpg";
    private readonly HttpClient _client = host.Client(factory);

    private static HttpResponseMessage File(string type, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = new HttpResponseMessage(status) { Content = new ByteArrayContent([1, 2, 3, 4]) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(type);
        response.Content.Headers.LastModified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
        return response;
    }

    private static string TypeOf(string path) => Path.GetExtension(path) switch
    {
        ".jpg" => "image/jpeg", ".webp" => "image/webp", _ => "video/webm"
    };

    // A file name the proxy refuses would show visitors a broken picture although the file exists.
    [Theory]
    [MemberData(nameof(TestData.MediaFiles), MemberType = typeof(TestData))]
    public async Task PublishedFile_Request_ReachesItsStoredObject(string path)
    {
        host.Objects.Answer = _ => File(TypeOf(path));
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/images/catalogue" + path, host.Objects.Last!.RequestUri!.AbsolutePath);
        Assert.Equal(TypeOf(path), response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(4, (await response.Content.ReadAsByteArrayAsync()).Length);
    }

    [Theory]
    [MemberData(nameof(TestData.MediaOriginals), MemberType = typeof(TestData))]
    public async Task PublishedOriginal_StaffChoice_IsAcceptedOnlyForItsOwnUse(string path)
    {
        var media = factory.Services.GetRequiredService<PublicationMedia>();
        var film = path.EndsWith(".webm");
        Assert.Equal(film, await media.AvailableAsync(path, MediaUse.Film));
        Assert.Equal(!film, await media.AvailableAsync(path));
        Assert.Equal(!film, await media.AvailableAsync(path, MediaUse.Poster));
        Assert.Contains(path, film ? media.Films : media.Photos);
        // Losing the file in storage must block publication.
        factory.Assets.UnavailableKey = "catalogue" + path;
        try { Assert.False(await media.AvailableAsync(path, film ? MediaUse.Film : MediaUse.Photograph)); }
        finally { factory.Assets.UnavailableKey = null; }
    }

    [Theory]
    [InlineData("/images/sites/petra/IMG0.JPG")]
    [InlineData("/images/sites/petra/img0.png")]
    [InlineData("/images/sites/petra/img0.jpg.exe")]
    [InlineData("/images/sites/petra/.jpg")]
    [InlineData("/images/sites/petra/")]
    [InlineData("/images/")]
    [InlineData("/images/%2e%2e/secret.jpg")]
    [InlineData("/images/a%2f..%2fb.jpg")]
    [InlineData("/images/sites//img0.jpg")]
    [InlineData("/images/uploads/photo.webp")]
    [InlineData("/images/uploads/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("/videos/explainers/petra.mp4")]
    [InlineData("/images/sites/petra/img0.svg")]
    public async Task UnsafeOrUnknownName_Request_NeverReachesStorage(string path)
    {
        var asked = false;
        host.Objects.Answer = _ => { asked = true; return File("image/jpeg"); };
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(asked);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.NotFound, HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotModified, HttpStatusCode.NotModified)]
    public async Task StorageStatus_IsPassedOnWithoutRevealingPrivateObjects(HttpStatusCode storage, HttpStatusCode visitor)
    {
        host.Objects.Answer = _ => new(storage);
        Assert.Equal(visitor, (await _client.GetAsync(Photo)).StatusCode);
    }

    [Fact]
    public async Task Film_Seeking_ForwardsTheRangeButNoCookies()
    {
        host.Objects.Answer = _ =>
        {
            var part = File("video/webm", HttpStatusCode.PartialContent);
            part.Content.Headers.ContentRange = new ContentRangeHeaderValue(0, 3, 100);
            return part;
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/videos/explainers/petra.webm");
        request.Headers.Add("Range", "bytes=0-3");
        request.Headers.Add("Cookie", "heritagetrail.auth=private");
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 0-3/100", response.Content.Headers.ContentRange!.ToString());
        Assert.Equal("bytes=0-3", host.Objects.Last!.Headers.Range!.ToString());
        Assert.False(host.Objects.Last.Headers.Contains("Cookie"));
    }

    [Fact]
    public async Task Film_RangePastTheEnd_KeepsTheRealLength()
    {
        host.Objects.Answer = _ =>
        {
            var refused = new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable) { Content = new ByteArrayContent([]) };
            refused.Content.Headers.ContentRange = new ContentRangeHeaderValue(100);
            return refused;
        };
        using var response = await _client.GetAsync("/videos/explainers/petra.webm");
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, response.StatusCode);
        Assert.Equal("bytes */100", response.Content.Headers.ContentRange!.ToString());
    }

    [Theory]
    [InlineData(Photo, "public, max-age=86400")]
    [InlineData("/images/uploads/0123456789abcdef0123456789abcdef.webp", "no-cache")]
    public async Task Photo_Caching_IsLongForTheCatalogueAndRecheckedForUploads(string path, string cache)
    {
        host.Objects.Answer = _ => File(TypeOf(path));
        using var response = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));
        Assert.Equal(cache, response.Headers.CacheControl!.ToString());
        Assert.Equal("\"v1\"", response.Headers.ETag!.Tag);
        Assert.Equal(2026, response.Content.Headers.LastModified!.Value.Year);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }
}
