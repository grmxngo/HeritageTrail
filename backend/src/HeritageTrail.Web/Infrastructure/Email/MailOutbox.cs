using System.Text;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>
/// Mail sender used when no SMTP server is configured: every mail becomes a standard .eml file in a local outbox.
/// </summary>
/// <remarks>
/// An .eml file is the format mail programs exchange, so the outbox can be checked by opening a file in any
/// mail client, and switching to a real server later changes nothing for the application.
/// </remarks>
public sealed class MailOutbox : IEmailSender
{
    private readonly string _dir;

    public MailOutbox(EnvironmentConfig config)
    {
        // The outbox lives under the data root (outside the repository), in the folder named by the environment.
        _dir = Path.Combine(WorkspacePaths.DataRoot, config.MailOutbox);
        Directory.CreateDirectory(_dir);
    }

    /// <inheritdoc />
    public async Task<string> SendAsync(string to, string subject, string body)
    {
        // A line break in a header would let a crafted address inject extra headers (for example Bcc:), so it
        // is refused here even though the address has already been validated.
        if (to.Contains('\r') || to.Contains('\n')) throw new ArgumentException("Invalid recipient.", nameof(to));

        // Timestamp plus a random suffix keeps file names unique and sorts them in sending order.
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N");

        // The subject is sent as UTF-8 text; the encoded-word form (=?UTF-8?B?…?=) keeps non-ASCII characters
        // such as "—" or "é" readable in every mail client.
        var encodedSubject = Convert.ToBase64String(Encoding.UTF8.GetBytes(subject));

        await File.WriteAllTextAsync(
            Path.Combine(_dir, $"{stamp}.eml"),
            $"To: {to}\r\nSubject: =?UTF-8?B?{encodedSubject}?=\r\nDate: {DateTime.UtcNow:R}\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{body}\r\n");

        return DomainContracts.MailOutbox;
    }
}
