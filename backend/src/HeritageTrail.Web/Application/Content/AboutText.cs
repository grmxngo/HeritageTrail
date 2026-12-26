using System.Text.RegularExpressions;
using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Application.Content;

/// <summary>One picture that a line of an About page names, and the heading or card it belongs to.</summary>
public sealed record TextPicture(string Title, string Address);

/// <summary>Reads the pictures out of the text of an About page. They are written as the last part of a line with "|".</summary>
public static partial class AboutText
{
    /// <summary>The form field for replacing one picture. The current address follows it.</summary>
    public const string PictureField = "picture:";

    [GeneratedRegex(@"^(?:##)?\s*(?<title>[^|\r\n]+?)\s*\|(?:[^\r\n]*\|)?[ \t]*(?<address>/(?:images|brand)/[^\s|]+)[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex PictureLine();

    /// <summary>Every picture in the text, in reading order.</summary>
    public static List<TextPicture> Pictures(string content) =>
        [.. PictureLine().Matches(content).Select(line => new TextPicture(line.Groups["title"].Value, line.Groups["address"].Value))];

    /// <summary>The uploaded files among those pictures.</summary>
    public static HashSet<string> Uploads(string content) =>
        [.. Pictures(content).Select(picture => picture.Address).Where(address => address.StartsWith(StorageConfig.UploadRoot, StringComparison.Ordinal))];

    /// <summary>The same text with one picture replaced wherever it is used.</summary>
    public static string Replace(string content, string current, string chosen) =>
        PictureLine().Replace(content, line => line.Groups["address"].Value == current
            ? line.Value[..(line.Groups["address"].Index - line.Index)] + chosen + line.Value[(line.Groups["address"].Index - line.Index + current.Length)..]
            : line.Value);
}
