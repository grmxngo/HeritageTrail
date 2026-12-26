using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HeritageTrail.Web.Application.Common;

/// <summary>
/// Small validation rules that several services share. Each one is pure (no database, no HTTP), so each is
/// covered by a plain unit test in InputRulesTests.
/// </summary>
public static class InputRules
{
    // The admin reply is validated by both the Razor form and AdminQueriesService.
    public const int MaxReplyLength = 5000;

    /// <summary>
    /// True for a text without a single visible character. A name made of zero-width characters would show as a blank row.
    /// </summary>
    public static bool IsBlank([NotNullWhen(false)] string? value) => value is null || value.All(c => char.IsWhiteSpace(c)
        || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.Control);

    public static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Longest search text accepted on the Heritage Sites page.</summary>
    public static int SearchLength => FieldLimits.Max("/sites", "q");

    private static readonly Regex EmailPattern = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
        RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// True for a short, well-formed address: something, an @, something, a dot, something, and no spaces.
    /// The pattern deliberately rejects line breaks, which closes the door on injected mail headers. The
    /// time limit stops a pathological address from keeping the CPU busy.
    /// </summary>
    public static bool IsEmail(string? value) =>
        value is not null && value.Length <= FieldLimits.Max("/contact", "email") && EmailPattern.IsMatch(value.Trim());

    /// <summary>
    /// Escapes a search text so that every regular-expression character in it is matched literally.
    /// Without this, a visitor typing ".*" would match every site and "(" would make the query fail.
    /// </summary>
    public static string LiteralSearch(string value) => Regex.Escape(value.Trim());

    /// <summary>
    /// Keeps paging inside safe limits: 1–50 items per page, page numbers from 1 up, and an offset that never
    /// overflows, whatever numbers are put in the address bar.
    /// </summary>
    public static (int Page, int Size, int Skip) Pagination(int page, int size)
    {
        size = Math.Clamp(size, 1, 50);
        // The upper bound for the page number is chosen so that (page - 1) * size still fits in an int.
        page = Math.Clamp(page, 1, int.MaxValue / size);
        return (page, size, (page - 1) * size);
    }

    /// <summary>
    /// Accepts catalogue image and video paths or absolute HTTP(S) addresses.
    /// </summary>
    public static bool IsSafeMediaUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var url = value.Trim();

        var isLocalPath = url.StartsWith('/') && !url.StartsWith("//")
            && (url.StartsWith("/images/", StringComparison.Ordinal)
                || url.StartsWith("/videos/", StringComparison.Ordinal));
        var isHttp = Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        return isLocalPath || isHttp;
    }
}
