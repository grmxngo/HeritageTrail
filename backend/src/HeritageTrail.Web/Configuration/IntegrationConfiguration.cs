using System.Net.Mail;

namespace HeritageTrail.Web.Configuration;

/// <summary>Resolves and validates infrastructure settings once, before serving requests.</summary>
public static class IntegrationConfiguration
{
    public static EmailSettings Email(IConfiguration values)
    {
        var key = values["RESEND_API_KEY"]?.Trim() ?? "";
        var from = values["RESEND_FROM"]?.Trim() ?? "";
        if (key.Length == 0 && from.Length == 0) return new();
        if (!key.StartsWith("re_", StringComparison.Ordinal) || key.Length <= 3 ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
            throw new InvalidOperationException("Set a valid RESEND_API_KEY for the API.");
        if (from.Any(char.IsControl) || from.Contains(',') || from.Contains(';') ||
            !MailAddress.TryCreate(from, out var sender) || !sender.Host.Contains('.'))
            throw new InvalidOperationException("Set RESEND_FROM to a single sender address.");
        return new() { ApiKey = key, From = from };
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
