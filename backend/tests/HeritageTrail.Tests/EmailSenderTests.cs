using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Infrastructure.Email;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class EmailSenderTests
{
    [Theory]
    [InlineData("friend@example.test\r\nBcc: another@example.test", "Invite")]
    [InlineData("friend@example.test,another@example.test", "Invite")]
    [InlineData("friend@example.test", "Subject\nBcc: another@example.test")]
    public async Task SendEmail_UnsafeHeadersOrRecipients_RejectsBeforeSending(string to, string subject)
    {
        var gmail = new GmailEmailSender(new EmailSettings { From = "sender@gmail.com", GmailAppPassword = "" });
        await Assert.ThrowsAsync<ArgumentException>(() => gmail.SendAsync(to, subject, "Hello"));
    }
}
