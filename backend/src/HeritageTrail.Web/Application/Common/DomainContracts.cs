using System.Collections.Frozen;
using System.Text.Json;

namespace HeritageTrail.Web.Application.Common;

public static class DomainContracts
{
    // The API owns access control and transitions between query states.
    public const string AdminRole = "admin";
    public const string CoordinatorRole = "coordinator";
    public const string MemberRole = "user";
    public const string QueryOpen = "Open";
    public const string QueryAnswered = "Answered";

    // These values also drive the public website.
    private static readonly JsonElement Domain = Read("domain.json");
    public static string AuthCookieName => Domain.GetProperty("authCookieName").GetString()!;
    public static string ImagesPrefix => Domain.GetProperty("imagesPrefix").GetString()!;
    public static string ThumbsPrefix => Domain.GetProperty("thumbsPrefix").GetString()!;
    public static IReadOnlyList<string> ThumbnailRoots { get; } = Domain.GetProperty("thumbnailFolders")
        .EnumerateArray().Select(folder => ImagesPrefix + folder.GetString()).ToArray();
    public static string MailAccepted => Domain.GetProperty("mailDelivery").GetProperty("accepted").GetString()!;
    public static string MailUnconfirmed => Domain.GetProperty("mailDelivery").GetProperty("unconfirmed").GetString()!;
    public static string MailFailed => Domain.GetProperty("mailDelivery").GetProperty("failed").GetString()!;
    public static int HomepagePlaces => Domain.GetProperty("homepagePlaces").GetInt32();
    public static IReadOnlyDictionary<string, string> EventTypes { get; } =
        Domain.GetProperty("programmeTypes").EnumerateArray().ToFrozenDictionary(
            item => item.GetProperty("code").GetString()!,
            item => item.GetProperty("singular").GetString()!,
            StringComparer.Ordinal);

    // The project includes shared/contracts in both build and publish outputs.
    internal static JsonElement Read(string fileName) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Content", "contracts", fileName)));
}
