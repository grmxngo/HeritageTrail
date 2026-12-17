using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>Submit one plain-text message. An ID confirms acceptance, not inbox delivery.</summary>
public sealed class ResendEmailSender(HttpClient client, EmailSettings settings) : IEmailSender
{
    public async Task<string> SendAsync(string to, string subject, string body)
    {
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to ||
            to.Contains('\r') || to.Contains('\n') || subject.Contains('\r') || subject.Contains('\n'))
            throw new ArgumentException("Invalid email recipient or subject.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        request.Content = JsonContent.Create(new { from = settings.From, to = new[] { to }, subject, text = body });
        try
        {
            using var response = await client.SendAsync(request);
            // Error bodies can include personal addresses. Do not log or expose them.
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("id", out var id) ||
                id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
                throw new InvalidDataException("Resend returned no message ID.");
            return DomainContracts.MailAccepted;
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException("Resend did not respond in time.", ex);
        }
    }
}
