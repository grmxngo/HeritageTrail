using System.Net.Mail;

namespace HeritageTrail.Web.Infrastructure.Email;

internal static class EmailHeaders
{
    internal static void Validate(string to, string subject)
    {
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to ||
            to.Contains('\r') || to.Contains('\n') || subject.Contains('\r') || subject.Contains('\n'))
            throw new ArgumentException("Invalid email recipient or subject.");
    }
}
