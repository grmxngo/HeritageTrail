namespace HeritageTrail.Web.Application.Abstractions;

public interface IEmailSender
{
    /// <summary>Returns the delivery status after SMTP acceptance. Throws if delivery fails.</summary>
    Task<string> SendAsync(string to, string subject, string body);
}
