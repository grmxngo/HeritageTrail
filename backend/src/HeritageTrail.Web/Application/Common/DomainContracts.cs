using System.Collections.Frozen;
using System.Text.Json;

namespace HeritageTrail.Web.Application.Common;

/// <summary>
/// Loads shared domain vocabulary and status/role constants from <c>shared/contracts/domain.json</c> so backend
/// services, controllers, and the Next.js frontend stay aligned on one canonical definition.
/// </summary>
public static class DomainContracts
{
    public const string AdminRoleConst = "admin";

    private sealed record Snapshot(
        string AuthCookieName,
        string AdminRole,
        string MemberRole,
        string QueryOpen,
        string QueryAnswered,
        string MailAccepted,
        string MailOutbox,
        string MailFailed,
        string ImagesPrefix,
        string ThumbsPrefix,
        FrozenDictionary<string, string> ProgrammeTypes);

    private static readonly Lazy<Snapshot> Data = new(Load);

    public static string AuthCookieName => Data.Value.AuthCookieName;
    public static string AdminRole => Data.Value.AdminRole;
    public static string MemberRole => Data.Value.MemberRole;
    public static string QueryOpen => Data.Value.QueryOpen;
    public static string QueryAnswered => Data.Value.QueryAnswered;
    public static string MailAccepted => Data.Value.MailAccepted;
    public static string MailOutbox => Data.Value.MailOutbox;
    public static string MailFailed => Data.Value.MailFailed;
    public static string ImagesPrefix => Data.Value.ImagesPrefix;
    public static string ThumbsPrefix => Data.Value.ThumbsPrefix;
    public static IReadOnlyDictionary<string, string> ProgrammeTypes => Data.Value.ProgrammeTypes;

    internal static string ResolveContractPath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var shared = Path.Combine(dir.FullName, "shared", "contracts", fileName);
            if (File.Exists(shared)) return shared;
            dir = dir.Parent;
        }

        var baseCopy = Path.Combine(AppContext.BaseDirectory, "Content", "contracts", fileName);
        if (File.Exists(baseCopy)) return baseCopy;

        var cwdCopy = Path.Combine(Directory.GetCurrentDirectory(), "Content", "contracts", fileName);
        if (File.Exists(cwdCopy)) return cwdCopy;

        throw new FileNotFoundException($"Could not locate shared/contracts/{fileName}.");
    }

    private static Snapshot Load()
    {
        var path = ResolveContractPath("domain.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;

        var roles = root.GetProperty("roles");
        var adminRole = roles.GetProperty("admin").GetString() ?? "";
        if (!string.Equals(adminRole, AdminRoleConst, StringComparison.Ordinal))
            throw new InvalidOperationException("Admin role in domain.json must match AdminRoleConst.");

        var queryStatuses = root.GetProperty("queryStatuses");
        var mailDelivery = root.GetProperty("mailDelivery");
        var programmes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("programmeTypes").EnumerateArray())
        {
            var code = item.GetProperty("code").GetString() ?? "";
            var singular = item.GetProperty("singular").GetString() ?? "";
            if (code.Length > 0) programmes[code] = singular;
        }

        return new Snapshot(
            AuthCookieName: root.GetProperty("authCookieName").GetString()!,
            AdminRole: adminRole,
            MemberRole: roles.GetProperty("member").GetString()!,
            QueryOpen: queryStatuses.GetProperty("open").GetString()!,
            QueryAnswered: queryStatuses.GetProperty("answered").GetString()!,
            MailAccepted: mailDelivery.GetProperty("accepted").GetString()!,
            MailOutbox: mailDelivery.GetProperty("outbox").GetString()!,
            MailFailed: mailDelivery.GetProperty("failed").GetString()!,
            ImagesPrefix: root.GetProperty("imagesPrefix").GetString()!,
            ThumbsPrefix: root.GetProperty("thumbsPrefix").GetString()!,
            ProgrammeTypes: programmes.ToFrozenDictionary(StringComparer.Ordinal));
    }
}
