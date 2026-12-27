using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class InputBoundaryTests
{
    [Theory]
    [InlineData("a@b.co")]
    [InlineData("first.last@example.com")]
    [InlineData("name+tag@example.com")]
    [InlineData("name@sub.domain.example.com")]
    [InlineData("o'brien@example.ie")]
    [InlineData("so_123@school.edu.vn")]
    [InlineData("UPPER@EXAMPLE.COM")]
    [InlineData("tên@ví-dụ.vn")]
    [InlineData("  padded@example.com  ")]
    public void Email_OrdinaryAddress_IsAccepted(string email) => Assert.True(InputRules.IsEmail(email));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("plain")]
    [InlineData("@example.com")]
    [InlineData("name@")]
    [InlineData("name@example")]
    [InlineData("name@.")]
    [InlineData("name@example.")]
    [InlineData("two@@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("has space@example.com")]
    [InlineData("name@exa mple.com")]
    [InlineData("name@example.com other@example.com")]
    [InlineData("name\t@example.com")]
    [InlineData("name@example.com\nBcc: x@example.com")]
    [InlineData("name\r\n@example.com")]
    public void Email_MalformedAddress_IsRefused(string? email) => Assert.False(InputRules.IsEmail(email));

    [Theory]
    [InlineData(253, true)]
    [InlineData(254, true)]
    [InlineData(255, false)]
    [InlineData(100000, false)]
    public void Email_Length_StopsAt254(int length, bool valid) =>
        Assert.Equal(valid, InputRules.IsEmail(new string('a', length - 5) + "@b.co"));

    [Theory]
    [InlineData("/images/sites/petra/img0.jpg", true)]
    [InlineData("/videos/explainers/petra.webm", true)]
    [InlineData("  /images/a.jpg ", true)]
    [InlineData("https://example.org/photo.jpg", true)]
    [InlineData("http://example.org/photo.jpg", true)]
    [InlineData("HTTPS://EXAMPLE.ORG/photo.jpg", true)]
    [InlineData("//example.org/photo.jpg", false)]
    [InlineData("/admin/sites", false)]
    [InlineData("/Images/a.jpg", false)]
    [InlineData("images/a.jpg", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("JaVaScRiPt:alert(1)", false)]
    [InlineData("data:image/png;base64,AAAA", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("ftp://example.org/a.jpg", false)]
    [InlineData("vbscript:msgbox", false)]
    [InlineData("blob:https://example.org/1", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void MediaAddress_Scheme_AllowsOnlyLibraryPathsAndHttp(string? url, bool safe) =>
        Assert.Equal(safe, InputRules.IsSafeMediaUrl(url));

    [Theory]
    [InlineData(1, 20, 1, 20, 0)]
    [InlineData(2, 20, 2, 20, 20)]
    [InlineData(3, 50, 3, 50, 100)]
    [InlineData(1, 1, 1, 1, 0)]
    [InlineData(7, 1, 7, 1, 6)]
    [InlineData(1, 50, 1, 50, 0)]
    [InlineData(1, 51, 1, 50, 0)]
    [InlineData(1, 0, 1, 1, 0)]
    [InlineData(1, -5, 1, 1, 0)]
    [InlineData(0, 20, 1, 20, 0)]
    [InlineData(-1, 20, 1, 20, 0)]
    [InlineData(int.MinValue, int.MinValue, 1, 1, 0)]
    [InlineData(1, int.MaxValue, 1, 50, 0)]
    [InlineData(int.MaxValue, 1, int.MaxValue, 1, 2147483646)]
    [InlineData(int.MaxValue, 50, 42949672, 50, 2147483550)]
    public void Pagination_AddressBarNumbers_GiveOneExactWindow(int page, int size, int expectedPage, int expectedSize, int skip) =>
        Assert.Equal((expectedPage, expectedSize, skip), InputRules.Pagination(page, size));

    [Theory]
    [InlineData("Angkor Wat", "angkor-wat")]
    [InlineData("  Angkor  Wat  ", "angkor-wat")]
    [InlineData("Huế Imperial City", "hue-imperial-city")]
    [InlineData("Schönbrunn Palace", "schonbrunn-palace")]
    [InlineData("Chichén Itzá", "chichen-itza")]
    [InlineData("Temple Walk — Angkor", "temple-walk-angkor")]
    [InlineData("St. Paul's", "st-paul-s")]
    [InlineData("100% Stone", "100-stone")]
    [InlineData("A/B\\C", "a-b-c")]
    [InlineData("../../admin", "admin")]
    [InlineData("---", null)]
    [InlineData("東京", null)]
    [InlineData("<script>", "script")]
    [InlineData("UPPER case 9", "upper-case-9")]
    public void Slug_AnyTitle_IsASafeAddress(string title, string? expected)
    {
        var slug = Slug.Create(title);
        Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", slug);
        // A title without Latin letters gets a short random code instead of an empty address.
        if (expected is null) Assert.Equal(8, slug.Length);
        else Assert.Equal(expected, slug);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" \t\n", null)]
    [InlineData(" text ", "text")]
    public void OptionalText_Blank_IsStoredAsMissing(string? typed, string? stored) =>
        Assert.Equal(stored, InputRules.CleanOptional(typed));

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef.webp", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef.webp", false)]
    [InlineData("0123456789abcdef0123456789abcde.webp", false)]
    [InlineData("0123456789abcdef0123456789abcdef0.webp", false)]
    [InlineData("0123456789abcdef0123456789abcdeg.webp", false)]
    [InlineData("0123456789abcdef0123456789abcdef.png", false)]
    [InlineData("0123456789abcdef0123456789abcdef.webp\n", false)]
    [InlineData("0123456789abcdef0123456789abcdefxwebp", false)]
    [InlineData("a/0123456789abcdef0123456789abcdef.webp", false)]
    [InlineData("../0123456789abcdef0123456789abcdef.webp", false)]
    [InlineData("", false)]
    public void UploadKey_OnlyGeneratedNames_AreManaged(string key, bool valid) =>
        Assert.Equal(valid, AssetRules.IsUploadKey(key));

    public static TheoryData<string, string> ThumbnailContract()
    {
        var rows = new TheoryData<string, string>();
        foreach (var rule in TestData.Read("shared", "thumbnails.test.json").EnumerateObject())
            rows.Add(rule.Name, rule.Value.GetString()!);
        rows.Add("/images/sites/no-extension", "/images/thumbs/sites/no-extension.webp");
        rows.Add("", "");
        return rows;
    }

    [Theory]
    [MemberData(nameof(ThumbnailContract))]
    public void Thumbnail_SharedContract_MatchesTheWebsite(string path, string expected) =>
        Assert.Equal(expected, MediaPaths.Thumb(path));

    [Fact]
    public void Thumbnail_MissingPath_IsEmpty() => Assert.Equal("", MediaPaths.Thumb(null));

    [Theory]
    [InlineData("walk", true)]
    [InlineData("cultural", true)]
    [InlineData("exhibition", true)]
    [InlineData("awareness", true)]
    [InlineData("Walk", false)]
    [InlineData("seminar", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ProgrammeType_OnlyTheFourInTheBrief_AreValid(string? code, bool valid) =>
        Assert.Equal(valid, EventTypes.IsValid(code));

    [Fact]
    public void FieldLimit_UnknownField_FailsLoudlyInsteadOfAllowingAnyLength() =>
        Assert.Throws<InvalidOperationException>(() => FieldLimits.Max("/contact", "nickname"));

    [Theory]
    [InlineData(3, 0, 0, 50, 50, true)]
    [InlineData(3, 2, 2, 50, 50, true)]
    [InlineData(300, 150, 400, 0, 100, true)]
    [InlineData(2, 2, 2, 50, 50, false)]
    [InlineData(301, 2, 2, 50, 50, false)]
    [InlineData(3, 1, 2, 50, 50, false)]
    [InlineData(3, 151, 2, 50, 50, false)]
    [InlineData(3, 2, 1, 50, 50, false)]
    [InlineData(3, 2, 401, 50, 50, false)]
    [InlineData(3, 2, 2, -1, 50, false)]
    [InlineData(3, 2, 2, 101, 50, false)]
    [InlineData(3, 2, 2, 50, -1, false)]
    [InlineData(3, 2, 2, 50, 101, false)]
    public void PhotoNote_Limits_AreInclusive(int description, int credit, int source, int x, int y, bool valid)
    {
        var note = new PhotoInput
        {
            Description = " " + new string('d', description) + " ", Credit = new string('c', credit),
            Source = new string('s', source), FocusX = x, FocusY = y
        };
        Assert.Equal(valid, note.Valid);
        if (valid) Assert.Equal(description, note.Attach("/a.webp").Description.Length);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("\n  \n", 0)]
    [InlineData("1802 | Gia Long founds the dynasty", 1)]
    [InlineData("1802 | One\r\n1945 | Two\n", 2)]
    [InlineData("c. 1150 | Text | with a separator", 1)]
    public void Timeline_CompleteRows_KeepTheirOrder(string? text, int count)
    {
        var result = new SiteInput { TimelineText = text }.ParseHistory(out var rows, out var quote);
        Assert.Empty(result);
        Assert.Equal(count, rows.Count);
        Assert.Null(quote);
        if (text?.Contains("separator") == true) Assert.Equal("Text | with a separator", rows[0].Text);
    }

    [Theory]
    [InlineData("1802", 1)]
    [InlineData("| no year", 1)]
    [InlineData("1802 |", 1)]
    [InlineData("1802 | One\n\nbroken", 3)]
    public void Timeline_IncompleteRow_NamesTheLine(string text, int line)
    {
        var result = new SiteInput { TimelineText = text }.ParseHistory(out _, out _);
        var problem = Assert.Single(result);
        Assert.Equal(nameof(SiteInput.TimelineText), problem.Field);
        Assert.Contains($"line {line} ", problem.Message);
    }

    [Theory]
    [InlineData("Stone remembers | Local saying", true)]
    [InlineData("Stone remembers", false)]
    [InlineData("| Local saying", false)]
    [InlineData("Stone remembers |  ", false)]
    public void Quotation_NeedsItsSource(string text, bool valid)
    {
        var result = new SiteInput { QuoteText = text }.ParseHistory(out _, out var quote);
        Assert.Equal(valid, result.Count == 0);
        Assert.Equal(valid, quote is { Text: "Stone remembers", Source: "Local saying" });
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData(" , ,", 0)]
    [InlineData("a, b ,c", 3)]
    public void CommaList_BlankEntries_AreDropped(string? text, int count) => Assert.Equal(count, SiteInput.SplitList(text).Count);

    [Theory]
    [InlineData(null, 0)]
    [InlineData("\r\n \n", 0)]
    [InlineData("one\r\n\r\n two ", 2)]
    public void Lines_BlankRows_AreDropped(string? text, int count)
    {
        Assert.Equal(count, SiteInput.SplitLines(text).Count);
        Assert.Equal(count, EventInput.ParseItinerary(text).Count);
        Assert.All(SiteInput.SplitLines(text), line => Assert.Equal(line.Trim(), line));
    }
}
