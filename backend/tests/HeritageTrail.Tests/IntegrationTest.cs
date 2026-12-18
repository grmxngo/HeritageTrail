using System.Text;
using System.Text.Json;
using HeritageTrail.Web.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeritageTrail.Tests;

// All integration tests share one isolated database. Each test gets a fresh cookie jar.
[CollectionDefinition(nameof(IntegrationTest))]
public sealed class IntegrationCollection : ICollectionFixture<TestAppFactory>;

public abstract class IntegrationTest(TestAppFactory factory) : IDisposable
{
    protected readonly TestAppFactory _factory = factory;
    protected readonly HttpClient _client = factory.NewClient();
    protected readonly IHeritageTrailDb _db = factory.Services.GetRequiredService<IHeritageTrailDb>();

    public void Dispose() => _client.Dispose();

    protected static string UniqueEmail(string prefix = "user") =>
        $"{prefix}-{Guid.NewGuid():N}@test.local";

    protected async Task<HttpResponseMessage> RegisterAsync(string email, string password = "Password123") =>
        await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Test User\",\"email\":\"{email}\",\"password\":\"{password}\",\"occupation\":\"Student\"}}",
            Encoding.UTF8, "application/json"));

    protected static readonly byte[] PixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    protected static Dictionary<string, string> SiteForm(string token, string name, string slug, string location) => new()
    {
        ["__RequestVerificationToken"] = token,
        ["Input.Name"] = name,
        ["Input.Slug"] = slug,
        ["Input.Category"] = "Temples",
        ["Input.Location"] = location,
        ["Input.HistoricalBackground"] = "Built for the test suite.",
        ["Input.ArchitectureSignificance"] = "Its arches are load-bearing.",
        ["Input.IsAssociated"] = "false"
    };

    protected static JsonDocument Json(string body) => JsonDocument.Parse(body);

    protected static List<string> SiteNames(JsonDocument listing) =>
        listing.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToList();
}
