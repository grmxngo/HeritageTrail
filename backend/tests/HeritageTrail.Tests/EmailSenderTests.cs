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
    public async Task Rejects_extra_recipients_and_line_breaks_before_sending(string to, string subject)
    {
        var gmail = new GmailEmailSender(new EmailSettings { From = "sender@gmail.com", GmailAppPassword = "" });
        await Assert.ThrowsAsync<ArgumentException>(() => gmail.SendAsync(to, subject, "Hello"));

        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var outbox = new MailOutbox(new EnvironmentConfig { MailOutbox = directory.FullName });
            await Assert.ThrowsAsync<ArgumentException>(() => outbox.SendAsync(to, subject, "Hello"));
            Assert.Empty(directory.EnumerateFiles());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
