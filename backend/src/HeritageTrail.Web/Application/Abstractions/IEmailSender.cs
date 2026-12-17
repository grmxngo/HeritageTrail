namespace HeritageTrail.Web.Application.Abstractions;

/// <summary>
/// Submits one email and reports acceptance or local storage.
/// </summary>
/// <remarks>The host chooses a local outbox or Resend through configuration.</remarks>
public interface IEmailSender
{
    /// <summary>
    /// Sends <paramref name="body"/> to <paramref name="to"/> and returns a status text that is stored with the
    /// invitation: "saved-to-outbox" or "accepted-by-mail-server".
    /// </summary>
    Task<string> SendAsync(string to, string subject, string body);
}
