using System.Net.Mail;

namespace HeritageTrail.Web.Configuration;

/// <summary>Resolves and validates infrastructure settings once, before serving requests.</summary>
public static class IntegrationConfiguration
{
    /// <summary>Reads the Gmail account. Null means that no account is set up and no email can be sent.</summary>
    public static EmailSettings? Email(IConfiguration values)
    {
        var gmail = values["GMAIL_ADDRESS"]?.Trim() ?? "";
        var password = values["GMAIL_APP_PASSWORD"]?.Replace(" ", "") ?? "";
        if (gmail.Length == 0 && password.Length == 0) return null;
        if (!MailAddress.TryCreate(gmail, out var account) || account.Address != gmail ||
            !account.Host.Equals("gmail.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("GMAIL_ADDRESS must be a single Gmail address.");
        if (password.Length != 16 || !password.All(char.IsAsciiLetterOrDigit))
            throw new InvalidOperationException("Set GMAIL_APP_PASSWORD to the 16-character Google app password.");
        return new() { From = gmail, GmailAppPassword = password };
    }

    /// <summary>Reads the address and keys of the file storage. All of them are required.</summary>
    public static StorageConfig Storage(IConfiguration values)
    {
        string Required(string key) => !string.IsNullOrWhiteSpace(values[key])
            ? values[key]! : throw new InvalidOperationException($"Missing {key}.");

        var endpoint = HttpUri(Required("HT_S3_ENDPOINT"), "HT_S3_ENDPOINT");
        if (endpoint.AbsolutePath != "/") throw new InvalidOperationException("HT_S3_ENDPOINT cannot include a path.");
        var secret = values["HT_S3_SECRET_FILE"] is { Length: > 0 } path
            ? File.ReadAllText(path).TrimEnd('\r', '\n') : Required("HT_S3_SECRET");
        if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("Empty S3 secret.");
        return new StorageConfig
        {
            Endpoint = endpoint.Authority,
            ForceSsl = endpoint.Scheme == "https",
            AccessKey = Required("HT_S3_KEY"),
            SecretKey = secret,
            Bucket = Required("HT_S3_BUCKET"),
            PublicBase = HttpUri(Required("HT_S3_PUBLIC"), "HT_S3_PUBLIC").AbsoluteUri.TrimEnd('/')
        };
    }

    /// <summary>Accepts a plain http(s) address only, so that no password can hide inside it.</summary>
    internal static Uri HttpUri(string value, string name)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new InvalidOperationException($"{name} must be an absolute HTTP(S) URL without credentials, query or fragment.");
        return uri;
    }
}
