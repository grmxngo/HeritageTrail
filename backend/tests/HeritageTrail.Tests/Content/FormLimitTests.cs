using System.Net;
using System.Net.Http.Json;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>
/// The limits in shared/contracts/fields.json are promised to visitors by the website. The API must accept a value
/// of exactly that length and refuse one more character.
/// </summary>
[Collection(nameof(IntegrationTest))]
public sealed class FormLimitTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private static string Fill(string field, int length) =>
        field == "email" ? Guid.NewGuid().ToString("N") + new string('a', length - 42) + "@test.test" : new string('x', length);

    private static Dictionary<string, object> Valid(string page) => page switch
    {
        "/register" => new()
        {
            ["name"] = "Limit", ["email"] = UniqueEmail("limit"), ["password"] = "Password123", ["occupation"] = "Student",
            ["phone"] = "0123", ["address"] = "1 Street", ["organization"] = "School"
        },
        "/contact" => new() { ["name"] = "Limit", ["email"] = UniqueEmail("limit"), ["message"] = "Hello", ["operationId"] = Guid.NewGuid() },
        "/account" => new() { ["subject"] = "Limit", ["message"] = "Hello", ["operationId"] = Guid.NewGuid() },
        _ => throw new ArgumentException(page)
    };

    private static string Endpoint(string page) => page switch
    {
        "/register" => "/api/v1/auth/register", "/contact" => "/api/v1/contact", _ => "/api/v1/account/queries"
    };

    private async Task<HttpStatusCode> SendAsync(string page, Dictionary<string, object> body)
    {
        if (page == "/account") return (await (await _factory.MemberAsync()).PostAsJsonAsync(Endpoint(page), body)).StatusCode;
        using var visitor = _factory.NewPeer();
        using var response = await visitor.PostAsJsonAsync(Endpoint(page), body);
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            // The website shows "error", or the framework's "title" when a field is missing from the JSON.
            var answer = Json(await response.BodyAsync()).RootElement;
            Assert.True(answer.TryGetProperty("error", out var message) || answer.TryGetProperty("title", out message));
            Assert.NotEmpty(message.GetString()!);
        }
        return response.StatusCode;
    }

    public static TheoryData<string, string, int> Limits()
    {
        var rows = new TheoryData<string, string, int>();
        foreach (var rule in TestData.Read("shared", "contracts", "fields.json").EnumerateArray())
            if (TestData.Text(rule, "page") is "/register" or "/contact" or "/account")
                rows.Add(TestData.Text(rule, "page"), TestData.Text(rule, "field"), rule.GetProperty("max").GetInt32());
        return rows;
    }

    [Theory]
    [MemberData(nameof(Limits))]
    public async Task Field_ExactlyAtTheLimit_IsSaved(string page, string field, int max)
    {
        var body = Valid(page);
        body[field] = Fill(field, max);
        Assert.Equal(max, ((string)body[field]).Length);
        Assert.Equal(HttpStatusCode.OK, await SendAsync(page, body));
    }

    [Theory]
    [MemberData(nameof(Limits))]
    public async Task Field_OneCharacterOver_IsRefused(string page, string field, int max)
    {
        var body = Valid(page);
        body[field] = Fill(field, max + 1);
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(page, body));
    }

    public static TheoryData<string, string, string> RequiredFields()
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var (page, fields) in new[]
                 {
                     ("/register", new[] { "name", "email", "password", "occupation" }),
                     ("/contact", ["name", "email", "message"]), ("/account", ["subject", "message"])
                 })
            foreach (var field in fields)
                foreach (var state in new[] { "missing", "empty", "spaces" }) rows.Add(page, field, state);
        return rows;
    }

    [Theory]
    [MemberData(nameof(RequiredFields))]
    public async Task RequiredField_NotFilledIn_IsRefused(string page, string field, string state)
    {
        var body = Valid(page);
        if (state == "missing") body.Remove(field);
        else body[field] = state == "empty" ? "" : " \t ";
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(page, body));
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("address")]
    [InlineData("organization")]
    public async Task OptionalField_LeftOut_StillCreatesTheAccount(string field)
    {
        var body = Valid("/register");
        body.Remove(field);
        Assert.Equal(HttpStatusCode.OK, await SendAsync("/register", body));
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    public async Task Password_MinimumLength_IsEight(int length, bool accepted)
    {
        var body = Valid("/register");
        body["password"] = new string('p', length);
        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, await SendAsync("/register", body));
    }

    [Theory]
    [InlineData("/contact")]
    [InlineData("/account")]
    public async Task Submission_WithoutFormId_IsRefused(string page)
    {
        var body = Valid(page);
        body["operationId"] = Guid.Empty;
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(page, body));
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("'; DROP TABLE users; --")]
    [InlineData("{\"$gt\":\"\"}")]
    [InlineData("Tiếng Việt có dấu, 日本語, 🏯")]
    [InlineData("line one\nline two")]
    [InlineData("&lt;b&gt; & \"quotes\"")]
    public async Task ContactMessage_SpecialCharacters_AreStoredAsTypedAndEscapedForStaff(string text)
    {
        var id = Guid.NewGuid();
        var body = Valid("/contact");
        body["operationId"] = id;
        body["message"] = text;
        Assert.Equal(HttpStatusCode.OK, await SendAsync("/contact", body));
        var saved = await _db.ContactMessages.Find(m => m.OperationId == id.ToString("N")).SingleAsync();
        Assert.Equal(text, saved.Message);
        var page = await (await _factory.AdminAsync()).GetStringAsync("/admin/contact/details");
        Assert.DoesNotContain("<script>alert(1)", page);
    }

    [Theory]
    [InlineData(200, HttpStatusCode.OK)]
    [InlineData(201, HttpStatusCode.BadRequest)]
    public async Task Search_Length_StopsAt200(int length, HttpStatusCode expected)
    {
        using var visitor = _factory.NewPeer();
        Assert.Equal(expected, (await visitor.GetAsync("/api/v1/sites?q=" + new string('a', length))).StatusCode);
    }

    [Theory]
    [InlineData(".*")]
    [InlineData("^")]
    [InlineData("a|b")]
    [InlineData("(((")]
    [InlineData("[a-z]")]
    [InlineData("$where")]
    [InlineData("\\")]
    [InlineData("{\"$ne\":1}")]
    [InlineData("%")]
    [InlineData("(a+)+$")]
    [InlineData("<script>")]
    public async Task Search_PatternCharacters_AreNotAWildcard(string query)
    {
        using var visitor = _factory.NewPeer();
        using var response = await visitor.GetAsync("/api/v1/sites?q=" + Uri.EscapeDataString(query));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, Json(await response.BodyAsync()).RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Search_NullCharacter_IsRefused()
    {
        using var visitor = _factory.NewPeer();
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync("/api/v1/sites?q=a%00b")).StatusCode);
    }
}
