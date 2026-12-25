using System.Text;
using System.Text.Json;
using HeritageTrail.Web.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

// All integration tests share one isolated database. Each test gets a fresh cookie jar.
[CollectionDefinition(nameof(IntegrationTest))]
public sealed class IntegrationCollection : ICollectionFixture<TestAppFactory>;

public abstract class IntegrationTest(TestAppFactory factory) : IDisposable
{
    protected readonly TestAppFactory _factory = factory;
    protected readonly HttpClient _client = factory.NewPeer();
    protected readonly IHeritageTrailDb _db = factory.Services.GetRequiredService<IHeritageTrailDb>();

    public void Dispose() => _client.Dispose();

    protected async Task<string> TestMemberIdAsync() =>
        (await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync()).Id;

    protected static string UniqueEmail(string prefix = "user") =>
        $"{prefix}-{Guid.NewGuid():N}@test.local";

    protected async Task<HttpResponseMessage> RegisterAsync(string email, string password = "Password123") =>
        await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Test User\",\"email\":\"{email}\",\"password\":\"{password}\",\"occupation\":\"Student\"}}",
            Encoding.UTF8, "application/json"));

    /// <summary>The smallest photograph that the upload rules accept.</summary>
    protected static readonly byte[] PixelPng = SmallestPhoto();

    private static byte[] SmallestPhoto()
    {
        using var bitmap = new SkiaSharp.SKBitmap(640, 400);
        bitmap.Erase(SkiaSharp.SKColors.White);
        using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
        return png.ToArray();
    }

    protected static Dictionary<string, string> SiteForm(string token, string name, string slug, string location) => new()
    {
        ["__RequestVerificationToken"] = token,
        ["Input.Name"] = name,
        ["Input.Slug"] = slug,
        ["Input.Category"] = "Temples",
        ["Input.CountryCode"] = "GB", ["Input.Region"] = "", ["Input.Location"] = location,
        ["Input.HistoricalBackground"] = "Built for the test suite.",
        ["Input.ArchitectureSignificance"] = "Its arches are load-bearing.",
        ["Input.CulturalBackground"] = "Local festival", ["Input.Story"] = "", ["Input.FactsText"] = "",
        ["Input.Video"] = "", ["Input.ExplainerVideo"] = "", ["Input.GuideName"] = "",
        ["Input.TimelineText"] = "", ["Input.QuoteText"] = "", ["Input.Lat"] = "", ["Input.Lon"] = "",
        ["Input.IsAssociated"] = "false", ["Input.ShowOnHomepage"] = "false"
    };

    protected static JsonDocument Json(string body) => JsonDocument.Parse(body);

    protected static List<string> SiteNames(JsonDocument listing) =>
        listing.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToList();
}
