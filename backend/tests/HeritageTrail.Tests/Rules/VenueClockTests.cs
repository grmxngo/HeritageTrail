using System.Globalization;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>
/// Programme times are typed on the venue's clock and stored in UTC. A wrong offset sends visitors to the gate at
/// the wrong hour, so every zone is compared with the offset published in the IANA database.
/// </summary>
public sealed class VenueClockTests
{
    [Theory]
    [MemberData(nameof(TestData.TimeZones), MemberType = typeof(TestData))]
    public void VenueClock_WinterAndSummer_MatchesIanaOffsetBothWays(string id, int january, int july)
    {
        Assert.True(VenueTimeZones.TryResolve(id, out var zone));
        foreach (var (month, offset) in new[] { (1, january), (7, july) })
        {
            var typed = new DateTime(2030, month, 15, 9, 30, 0);
            var utc = VenueTimeZones.ToUtc(typed, zone);
            Assert.Equal(typed.AddMinutes(-offset), utc);
            Assert.Equal(typed.ToString(EventInput.LocalFormat, CultureInfo.InvariantCulture), EventInput.FormatLocal(utc, id));
        }
    }

    public static TheoryData<string> CommonZones()
    {
        var rows = new TheoryData<string>();
        foreach (var (id, _) in VenueTimeZones.Common) rows.Add(id);
        return rows;
    }

    [Theory]
    [MemberData(nameof(CommonZones))]
    public void CommonZone_StaffList_HasALabelAndIsNotRepeatedBelow(string id)
    {
        Assert.True(VenueTimeZones.TryResolve(id, out _));
        Assert.NotEmpty(VenueTimeZones.Common.Single(zone => zone.Id == id).Label);
        Assert.DoesNotContain(id, VenueTimeZones.Others());
    }

    [Theory]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("Hanoi")]
    [InlineData("GMT+7")]
    [InlineData("SE Asia Standard Time")]
    [InlineData("Asia/")]
    [InlineData("/")]
    [InlineData("../etc/passwd")]
    [InlineData("Asia/Ho_Chi_Minh; drop")]
    public void Zone_UnknownId_IsRefusedAndFallsBackToUtc(string id)
    {
        Assert.False(VenueTimeZones.TryResolve(id, out _));
        var utc = new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(utc, VenueTimeZones.Local(utc, id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(" UTC ")]
    public void Zone_Blank_MeansUtc(string? id)
    {
        Assert.Equal("UTC", VenueTimeZones.Normalize(id));
        Assert.True(VenueTimeZones.TryResolve(id, out var zone));
        Assert.Equal(TimeSpan.Zero, zone.BaseUtcOffset);
    }

    [Theory]
    [InlineData("2030-04-10T07:00", true)]
    [InlineData(" 2030-04-10T07:00 ", true)]
    [InlineData("2030-04-10T0700", true)]
    [InlineData("2028-02-29T10:00", true)]
    [InlineData("2030-12-31T23:59", true)]
    [InlineData("2030-02-29T10:00", false)]
    [InlineData("2030-04-31T10:00", false)]
    [InlineData("2030-13-01T10:00", false)]
    [InlineData("2030-04-10T24:00", false)]
    [InlineData("2030-04-10T07:60", false)]
    [InlineData("2030-04-10", false)]
    [InlineData("2030-04-10 07:00", false)]
    [InlineData("10/04/2030 07:00", false)]
    [InlineData("2030-04-10T07:00Z", false)]
    [InlineData("2030-04-10T07:00:00", false)]
    [InlineData("tomorrow", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void LocalTime_FormText_AcceptsOnlyARealDateAndTime(string? text, bool valid) =>
        Assert.Equal(valid, EventInput.TryParseLocal(text, out _));

    [Fact]
    public void FormatLocal_MissingDate_LeavesTheFieldEmpty() => Assert.Equal("", EventInput.FormatLocal(default, "UTC"));
}
