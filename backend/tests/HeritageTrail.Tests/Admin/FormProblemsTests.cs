using System.Net;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>A refused admin form lists every problem at once, so nobody corrects them one by one.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class FormProblemsTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private async Task<string> Post(string path, string form, Dictionary<string, string> fields)
    {
        await Http.LoginAsync(_client, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        fields["__RequestVerificationToken"] = await Http.TokenAsync(_client, form);
        var response = await _client.PostAsync(path, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.BodyAsync());
    }

    [Fact]
    public async Task Site_ManyMistakes_AreListedTogether()
    {
        var fields = SiteForm("", "", "", "");
        fields["Input.CountryCode"] = "XX";
        fields["Input.CulturalBackground"] = "";
        fields["Input.TimelineText"] = "1802";
        fields["Input.QuoteText"] = "No source";
        fields["Input.Lat"] = "91";
        fields["Input.Lon"] = "east";
        var html = await Post("/admin/sites", "/admin/sites/new", fields);
        foreach (var message in new[] { "Name is required.", "Location is required.", "Choose a country", "Cultural background is required",
                     "Timeline line 1", "quotation | source", "Latitude must be", "Longitude must be", "At least one photograph" })
            Assert.Contains(message, html);
    }

    [Fact]
    public async Task Programme_ManyMistakes_AreListedTogether()
    {
        var html = await Post("/admin/events", "/admin/events/new", new()
        {
            ["Input.Title"] = "", ["Input.Slug"] = "", ["Input.Type"] = "party", ["Input.TimeZone"] = "Mars/Base",
            ["Input.StartDate"] = "tomorrow", ["Input.EndDate"] = "", ["Input.SiteId"] = "", ["Input.MeetingTime"] = "",
            ["Input.Venue"] = "", ["Input.GuideName"] = "", ["Input.Description"] = "", ["Input.ItineraryText"] = ""
        });
        foreach (var message in new[] { "programme types", "time zone of the venue", "start date", "Describe the programme",
                     "venue or meeting point", "itinerary step" })
            Assert.Contains(message, html);
    }

    [Theory]
    [InlineData("0202-01-05T10:00", "0202-01-05T12:00", "Check the year")]
    [InlineData("1999-12-31T10:00", "1999-12-31T12:00", "Check the year")]
    [InlineData("9999-01-05T10:00", "9999-01-05T12:00", "Check the year")]
    [InlineData("2027-01-05T10:00", "2029-01-05T12:00", "at most one year")]
    [InlineData("2027-01-05T10:00", "2027-01-05T09:00", "after the start")]
    public async Task Programme_ImplausibleDate_IsRefused(string start, string end, string message)
    {
        var html = await Post("/admin/events", "/admin/events/new", new()
        {
            ["Input.Title"] = "Date check", ["Input.Slug"] = "", ["Input.Type"] = "walk", ["Input.TimeZone"] = "UTC",
            ["Input.StartDate"] = start, ["Input.EndDate"] = end, ["Input.SiteId"] = "", ["Input.MeetingTime"] = "",
            ["Input.Venue"] = "Gate", ["Input.GuideName"] = "", ["Input.Description"] = "A walk.", ["Input.ItineraryText"] = "Walk"
        });
        Assert.Contains(message, html);
    }
}
