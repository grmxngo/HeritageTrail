using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>One authenticated Gmail submission per request, with mandatory STARTTLS.</summary>
public sealed class GmailEmailSender(EmailSettings? settings) : IEmailSender
{
    public bool Configured => settings is not null;

    /// <summary>Sends one email through Gmail.</summary>
    public async Task<string> SendAsync(string to, string subject, string body)
    {
        EmailHeaders.Validate(to, subject);
        if (settings is null) throw new DeliveryRejectedException("Gmail delivery is not configured.");
        var message = new MimeMessage
        {
            Subject = subject,
            Body = new TextPart("plain") { Text = body }
        };
        message.From.Add(new MailboxAddress("HeritageTrail", settings.From));
        message.To.Add(MailboxAddress.Parse(to));

        using var client = new SmtpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls, timeout.Token);
            await client.AuthenticateAsync(settings.From, settings.GmailAppPassword, timeout.Token);
        }
        catch (Exception ex)
        {
            // No message has been submitted during connection and authentication.
            throw new DeliveryRejectedException("Gmail was unavailable before submission.", ex);
        }

        try
        {
            await client.SendAsync(message, timeout.Token);
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException("Gmail did not respond in time.", ex);
        }
        catch (SmtpCommandException ex)
        {
            // The SMTP response can contain addresses. Log only the status code.
            throw new DeliveryRejectedException($"Gmail rejected the message ({(int)ex.StatusCode}).");
        }
        // Dispose closes the connection without risking a second delivery on a failed QUIT.
        return DomainContracts.MailAccepted;
    }
}
