using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using MailKit.Net.Smtp;
using MailKit;
using MimeKit;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>Delivers plain-text invitation emails over SMTP using MailKit.</summary>
public sealed class SmtpEmailSender(EmailSettings settings) : IEmailSender
{
    /// <summary>Connects to the configured SMTP server, authenticates when credentials exist, and sends one message.</summary>
    public async Task<string> SendAsync(string to, string subject, string body)
    {
        // Build the plain-text MIME envelope.
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(settings.From));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        // Send over a bounded-timeout SMTP session and disconnect cleanly.
        using var client = new SmtpClient { Timeout = 15000 };
        await client.ConnectAsync(settings.Host, settings.Port, settings.Security);
        if (settings.User.Length > 0)
            await client.AuthenticateAsync(settings.User, settings.Password);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
        return DomainContracts.MailAccepted;
    }
}
