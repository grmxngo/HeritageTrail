using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;

namespace HeritageTrail.Tests;

public static class Http
{
    public static async Task<string> TokenAsync(HttpClient client, string path)
    {
        var html = await client.GetStringAsync(path);
        var m = Regex.Match(html, "__RequestVerificationToken[^>]*value=\"([^\"]+)\"");
        if (!m.Success)
        {
            throw new InvalidOperationException($"No antiforgery token found at {path}");
        }

        return m.Groups[1].Value;
    }

    /// <summary>Everybody logs in through the one login page, which calls this API.</summary>
    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        HttpApi.LoginAsync(client, email, password);

    public static async Task<string> BodyAsync(this HttpResponseMessage response) =>
        await response.Content.ReadAsStringAsync();
}

public static class HttpApi
{
    /// <summary>Signs in through the JSON API (the public surface) and keeps the cookie.</summary>
    public static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        await client.PostAsync("/api/v1/auth/login", Json(email, password));

    public static StringContent Json(string email, string password) =>
        new(JsonSerializer.Serialize(new { email, password }), Encoding.UTF8, "application/json");
}
