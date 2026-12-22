namespace HeritageTrail.Web.Application.Abstractions;

// Only use this when the provider definitely did not accept the message.
public sealed class DeliveryRejectedException(string message, Exception? inner = null) : IOException(message, inner);

public interface IEmailSender
{
    /// <summary>Returns the delivery status after SMTP acceptance. Throws if delivery fails.</summary>
    Task<string> SendAsync(string to, string subject, string body);
}
