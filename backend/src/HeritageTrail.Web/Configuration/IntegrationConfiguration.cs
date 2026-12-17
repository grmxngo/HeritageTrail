using MailKit.Security;
using MimeKit;

namespace HeritageTrail.Web.Configuration;

/// <summary>Resolves and validates infrastructure settings once, before serving requests.</summary>
public static class IntegrationConfiguration
{
    /// <summary>Reads and validates HT_SMTP_* environment overrides, returning disabled settings when no host is set.</summary>
    public static EmailSettings Email(IConfiguration values)
    {
        var host = values["HT_SMTP_HOST"]?.Trim() ?? "";
        if (host.Length == 0) return new();
        var portText = values["HT_SMTP_PORT"];
        var port = string.IsNullOrWhiteSpace(portText) ? 587 :
            int.TryParse(portText, out var parsed) && parsed is > 0 and <= 65535 ? parsed :
            throw new InvalidOperationException("HT_SMTP_PORT must be between 1 and 65535.");
        var security = values["HT_SMTP_SECURITY"]?.ToLowerInvariant() switch
        {
            null or "" => port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls,
            "starttls" => SecureSocketOptions.StartTls,
            "tls" => SecureSocketOptions.SslOnConnect,
            "none" => SecureSocketOptions.None,
            _ => throw new InvalidOperationException("HT_SMTP_SECURITY must be starttls, tls or none.")
        };
        var from = values["HT_SMTP_FROM"] ?? "";
        if (!MailboxAddress.TryParse(from, out _))
            throw new InvalidOperationException("HT_SMTP_FROM must be a valid sender address.");
        var user = values["HT_SMTP_USER"] ?? "";
        var password = values["HT_SMTP_PASSWORD"] ?? "";
        if ((user.Length > 0) != (password.Length > 0))
            throw new InvalidOperationException("Set HT_SMTP_USER and HT_SMTP_PASSWORD together.");
        if (user.Length > 0 && security == SecureSocketOptions.None)
            throw new InvalidOperationException("SMTP credentials require TLS.");
        return new() { Host = host, Port = port, From = from, User = user, Password = password, Security = security };
    }

    /// <summary>Applies HT_S3_* overrides onto the environment storage defaults and validates S3 endpoints.</summary>
    public static StorageConfig Storage(IConfiguration values, StorageConfig defaults)
    {
        string Value(string key, string fallback) => string.IsNullOrWhiteSpace(values[key]) ? fallback : values[key]!;
        var storage = defaults with
        {
            Provider = Value("HT_S3_PROVIDER", defaults.Provider).ToLowerInvariant(),
            Endpoint = Value("HT_S3_ENDPOINT", defaults.Endpoint),
            AccessKey = Value("HT_S3_KEY", defaults.AccessKey),
            SecretKey = values["HT_S3_SECRET_FILE"] is { Length: > 0 } path
                ? File.ReadAllText(path).TrimEnd('\r', '\n')
                : Value("HT_S3_SECRET", defaults.SecretKey),
            Bucket = Value("HT_S3_BUCKET", defaults.Bucket),
            PublicBase = Value("HT_S3_PUBLIC", defaults.PublicBase).TrimEnd('/')
        };
        if (storage.Provider == "local") return storage;
        if (storage.Provider != "s3") throw new InvalidOperationException("HT_S3_PROVIDER must be local or s3.");
        if (string.IsNullOrWhiteSpace(storage.AccessKey) || string.IsNullOrWhiteSpace(storage.SecretKey) ||
            string.IsNullOrWhiteSpace(storage.Bucket))
            throw new InvalidOperationException("S3 requires HT_S3_KEY, HT_S3_SECRET and HT_S3_BUCKET.");
        var endpoint = HttpUri(storage.Endpoint, "HT_S3_ENDPOINT");
        if (endpoint.AbsolutePath != "/") throw new InvalidOperationException("HT_S3_ENDPOINT cannot include a path.");
        _ = HttpUri(storage.PublicBase, "HT_S3_PUBLIC");
        if (storage.ForceSsl && endpoint.Scheme != "https")
            throw new InvalidOperationException("Storage ForceSsl requires an https endpoint.");
        return storage with { Endpoint = endpoint.Authority, ForceSsl = endpoint.Scheme == "https" };
    }

    private static Uri HttpUri(string value, string name)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new InvalidOperationException($"{name} must be an absolute HTTP(S) URL without credentials, query or fragment.");
        return uri;
    }
}
