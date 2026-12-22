using System.Net.Mail;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>Checks the parts of an email that come from user input.</summary>
internal static class EmailHeaders
{
    /// <summary>Rejects line breaks, which could be used to add extra headers or recipients.</summary>
    internal static void Validate(string to, string subject)
    {
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to ||
            to.Contains('\r') || to.Contains('\n') || subject.Contains('\r') || subject.Contains('\n'))
            throw new ArgumentException("Invalid email recipient or subject.");
    }
}
