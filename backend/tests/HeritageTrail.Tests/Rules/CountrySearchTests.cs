using HeritageTrail.Web.Application.Sites;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>A visitor may type a country as a code or a name. Checked against the ISO 3166 list of 195 states.</summary>
public sealed class CountrySearchTests
{
    [Theory]
    [MemberData(nameof(TestData.Countries), MemberType = typeof(TestData))]
    public void Country_IsoCodes_FindTheSameCountryInAnyCase(string code, string alpha3, string name)
    {
        Assert.True(SiteSearch.Countries.ContainsKey(code), name + " is missing from the staff form");
        foreach (var typed in new[] { code, code.ToLowerInvariant(), alpha3, alpha3.ToLowerInvariant() })
            Assert.Equal(code, SiteSearch.Country(SiteSearch.Fold(typed)));
    }

    [Theory]
    [MemberData(nameof(TestData.Countries), MemberType = typeof(TestData))]
    public void Country_CommonName_FindsTheCountry(string code, string alpha3, string name)
    {
        Assert.Equal(3, alpha3.Length);
        foreach (var typed in new[] { name, name.ToUpperInvariant(), "  " + name + " " })
            Assert.Equal(code, SiteSearch.Country(SiteSearch.Fold(typed)));
    }

    [Theory]
    [InlineData("UK", "GB")]
    [InlineData("U.K.", "GB")]
    [InlineData("u.k", "GB")]
    [InlineData("Britain", "GB")]
    [InlineData("Great Britain", "GB")]
    [InlineData("U.S.A.", "US")]
    [InlineData("U.S.", "US")]
    [InlineData("United States of America", "US")]
    [InlineData("Viet Nam", "VN")]
    [InlineData("Việt Nam", "VN")]
    [InlineData("VIETNAM", "VN")]
    [InlineData("Türkiye", "TR")]
    [InlineData("turkiye", "TR")]
    [InlineData("Turkey", "TR")]
    [InlineData("Burma", "MM")]
    [InlineData("Czech Republic", "CZ")]
    [InlineData("U.A.E.", "AE")]
    public void Country_EverydaySpelling_FindsTheCountry(string typed, string code) =>
        Assert.Equal(code, SiteSearch.Country(SiteSearch.Fold(typed)));

    [Theory]
    [InlineData("")]
    [InlineData("Atlantis")]
    [InlineData("Viet")]
    [InlineData("U..K")]
    [InlineData("St. Peter")]
    [InlineData("U.K.U.K.")]
    [InlineData("Hue")]
    [InlineData("Rome")]
    public void Country_NotACountry_IsLeftToTheTextSearch(string typed) =>
        Assert.Null(SiteSearch.Country(SiteSearch.Fold(typed)));

    [Theory]
    [InlineData("Huế", "hue")]
    [InlineData("Thành phố Hồ Chí Minh", "thanh pho ho chi minh")]
    [InlineData("Schönbrunn", "schonbrunn")]
    [InlineData("Topkapı", "topkapi")]
    [InlineData("TOPKAPI", "topkapi")]
    [InlineData("Straße", "strasse")]
    [InlineData("Kraków", "krakow")]
    [InlineData("Łódź", "lodz")]
    [InlineData("Røros", "roros")]
    [InlineData("Chichén Itzá", "chichen itza")]
    [InlineData("São Paulo", "sao paulo")]
    [InlineData("L’Aquila", "l'aquila")]
    [InlineData("  two   words\t", "two words")]
    [InlineData("line\nbreak", "line break")]
    [InlineData("   ", "")]
    [InlineData("東京", "東京")]
    [InlineData("Angkor Wat", "angkor wat")]
    public void Fold_AccentsCaseAndSpaces_AreIgnored(string typed, string expected)
    {
        Assert.Equal(expected, SiteSearch.Fold(typed));
        Assert.Equal(expected, SiteSearch.Fold(expected));
    }
}
