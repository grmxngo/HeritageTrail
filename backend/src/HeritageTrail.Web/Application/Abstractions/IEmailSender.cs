namespace HeritageTrail.Web.Application.Abstractions;

// Only use this when the provider definitely did not accept the message.
public sealed class DeliveryRejectedException(string message, Exception? inner = null) : IOException(message, inner);

public interface IEmailSender
{
    /// <summary>False when no mail account was set up, so a page can say so before promising a mail.</summary>
    bool Configured => true;

    /// <summary>Returns the delivery status after SMTP acceptance. Throws if delivery fails.</summary>
    Task<string> SendAsync(string to, string subject, string body);
}
