using System.Text.RegularExpressions;
using HeritageTrail.Web.Application.Common;
using Xunit;

namespace HeritageTrail.Tests;

public sealed class InputRulesTests
{
    [Theory]
    [InlineData("[", "Temple [East]", true)]
    [InlineData(".*", "Temple", false)]
    [InlineData("(west)", "Temple (West)", true)]
    public void Search_Metacharacters_MatchesLiteralText(string query, string candidate, bool expected)
    {
        Assert.Equal(expected, Regex.IsMatch(candidate, InputRules.LiteralSearch(query), RegexOptions.IgnoreCase));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(int.MaxValue, 50)]
    [InlineData(2, 1000)]
    public void Paginate_ExtremeInputs_PreventsNegativeOffsetsAndOverflow(int page, int size)
    {
        var result = InputRules.Pagination(page, size);
        Assert.InRange(result.Size, 1, 50);
        Assert.True(result.Page >= 1);
        Assert.Equal(((long)result.Page - 1) * result.Size, result.Skip);
    }

    [Theory]
    [InlineData("friend@example.com", true)]
    [InlineData("not-an-email", false)]
    [InlineData("friend@example.com\r\nBcc:other@example.com", false)]
    public void ValidateEmail_MixedInputs_AcceptsOnlySafeAddresses(string email, bool expected) =>
        Assert.Equal(expected, InputRules.IsEmail(email));

    [Theory]
    [InlineData(null, true)]
    [InlineData(" \t", true)]
    [InlineData("\u200b\u200d\ufeff", true)]
    [InlineData("می\u200cخواهم", false)]
    [InlineData("Ada", false)]
    public void IsBlank_InvisibleCharacters_CountsAsEmpty(string? value, bool expected) =>
        Assert.Equal(expected, InputRules.IsBlank(value));
}
