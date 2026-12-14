using HeritageTrail.Web.Infrastructure.Email;

namespace HeritageTrail.Web.Application.Abstractions;

/// <summary>
/// Sends one e-mail and reports what happened to it.
/// </summary>
/// <remarks>
/// The application has two implementations. <see cref="MailOutbox"/> writes each mail to a local folder and is
/// used when no SMTP server is configured (development, assessment on a laptop). <see cref="SmtpEmailSender"/>
/// hands the mail to a real server when the HT_SMTP_* variables are set. The rest of the application only knows
/// this interface, so switching between the two is a configuration change, not a code change.
/// </remarks>
public interface IEmailSender
{
    /// <summary>
    /// Sends <paramref name="body"/> to <paramref name="to"/> and returns a status text that is stored with the
    /// invitation: "saved-to-outbox" or "accepted-by-mail-server".
    /// </summary>
    Task<string> SendAsync(string to, string subject, string body);
}
