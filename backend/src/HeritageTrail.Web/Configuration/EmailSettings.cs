using MailKit.Security;

namespace HeritageTrail.Web.Configuration;

/// <summary>Validated SMTP delivery settings bound from HT_SMTP_* environment variables.</summary>
public sealed record EmailSettings
{
    /// <summary>SMTP server hostname; empty disables live SMTP and routes mail to the local outbox.</summary>
    public string Host { get; init; } = "";
    /// <summary>TCP port of the SMTP server (defaults to 587).</summary>
    public int Port { get; init; } = 587;
    /// <summary>RFC-compliant sender mailbox used in the From header.</summary>
    public string From { get; init; } = "";
    /// <summary>Optional SMTP authentication username.</summary>
    public string User { get; init; } = "";
    /// <summary>Optional SMTP authentication password.</summary>
    public string Password { get; init; } = "";
    /// <summary>Transport encryption mode negotiated with the SMTP server.</summary>
    public SecureSocketOptions Security { get; init; } = SecureSocketOptions.StartTls;
    /// <summary>True when a real SMTP host has been configured.</summary>
    public bool Enabled => Host.Length > 0;
}
