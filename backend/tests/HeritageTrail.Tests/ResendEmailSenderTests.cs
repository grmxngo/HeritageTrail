using System.Net;
using System.Text.Json;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class ResendEmailSenderTests
{
    private static readonly EmailSettings Settings = new() { ApiKey = "re_test", From = "demo@example.test" };

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => reply(request);
    }

    [Fact]
    public async Task Posts_one_plain_text_message_and_returns_acceptance_only_with_an_id()
    {
        const string body = "Huế <strong>plain text</strong>\nhttps://example.test/sites/hue";
        using var client = new HttpClient(new Handler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.resend.com/emails", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer " + Settings.ApiKey, request.Headers.Authorization!.ToString());
            var payload = await request.Content!.ReadAsStringAsync();
            Assert.DoesNotContain(Settings.ApiKey, payload);
            var message = JsonSerializer.Deserialize<JsonElement>(payload);
            Assert.Equal(Settings.From, message.GetProperty("from").GetString());
            Assert.Equal("friend@example.test", Assert.Single(message.GetProperty("to").EnumerateArray()).GetString());
            Assert.Equal("Invitation", message.GetProperty("subject").GetString());
            Assert.Equal(body, message.GetProperty("text").GetString());
            Assert.False(message.TryGetProperty("html", out _));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"sample"}""") };
        }));
        var sender = new ResendEmailSender(client, Settings);
        var result = await sender.SendAsync("friend@example.test", "Invitation", body);
        Assert.Equal(DomainContracts.MailAccepted, result);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task Provider_errors_never_expose_the_response_body(int status)
    {
        using var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
            { Content = new StringContent("private information") })));
        var sender = new ResendEmailSender(client, Settings);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => sender.SendAsync("friend@example.test", "Reply", "Hello"));
        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.DoesNotContain("private information", error.ToString());
    }

    [Fact]
    public async Task Missing_id_is_not_a_success()
    {
        using var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{}") })));
        var sender = new ResendEmailSender(client, Settings);
        await Assert.ThrowsAsync<InvalidDataException>(() => sender.SendAsync("friend@example.test", "Invite", "Hello"));
    }

    [Fact]
    public async Task Provider_timeout_is_a_delivery_failure()
    {
        using var client = new HttpClient(new Handler(_ => throw new TaskCanceledException()));
        var sender = new ResendEmailSender(client, Settings);
        await Assert.ThrowsAsync<TimeoutException>(() => sender.SendAsync("friend@example.test", "Invite", "Hello"));
    }

    [Theory]
    [InlineData("friend@example.test\r\nBcc: another@example.test", "Invite")]
    [InlineData("friend@example.test,another@example.test", "Invite")]
    [InlineData("friend@example.test", "Subject\nBcc: another@example.test")]
    public async Task Rejects_extra_recipients_and_line_breaks_before_sending(string to, string subject)
    {
        using var client = new HttpClient(new Handler(_ => throw new InvalidOperationException()));
        var sender = new ResendEmailSender(client, Settings);
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendAsync(to, subject, "Hello"));
    }
}
