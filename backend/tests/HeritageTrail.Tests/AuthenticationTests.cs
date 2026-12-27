using System.Net;
using System.Text;
using System.Text.Json;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class AuthenticationTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Register_CrossOrigin_RejectsWithoutCreatingMember()
    {
        var email = UniqueEmail();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/register")
        {
            Content = new StringContent($"{{\"name\":\"Visitor\",\"email\":\"{email}\",\"password\":\"Password123\"}}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Origin", "https://untrusted.example");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await _db.Users.CountDocumentsAsync(user => user.Email == email));
    }

    [Fact]
    public async Task PreviewLogin_Disabled_CreatesNoSession()
    {
        var response = await _client.GetAsync("/auth/dev-login?asUser=admin");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
            Assert.All(cookies, cookie => Assert.StartsWith("ht.flash=;", cookie));
        var me = await _client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Register_ValidUser_SignsInAndReturnsIdentity()
    {
        var email = UniqueEmail();
        var resp = await RegisterAsync(email);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains(email, await resp.BodyAsync());

        var me = await _client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Contains(email, await me.BodyAsync());
    }

    [Fact]
    public async Task Register_DuplicateEmail_RejectsRequest()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);

        var second = await RegisterAsync(email);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already registered", await second.BodyAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("too-long")]
    public async Task Register_InvalidOccupation_RejectsRequest(string? occupation)
    {
        var email = UniqueEmail();
        if (occupation == "too-long") occupation = new string('a', 201);
        var payload = JsonSerializer.Serialize(new { name = "Member", email, password = "Password123", occupation });
        var response = await _client.PostAsync("/api/v1/auth/register",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await _db.Users.CountDocumentsAsync(user => user.Email == email));
    }

    [Theory]
    [InlineData("Student")]
    [InlineData("Conservation specialist")]
    public async Task Register_PaddedOccupation_TrimsValue(string occupation)
    {
        var email = UniqueEmail();
        var payload = JsonSerializer.Serialize(new { name = "Member", email, password = "Password123", occupation = $"  {occupation}  " });
        var response = await _client.PostAsync("/api/v1/auth/register",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await _db.Users.Find(user => user.Email == email).FirstOrDefaultAsync();
        Assert.Equal(occupation, member?.Occupation);
    }

    [Fact]
    public async Task Register_ProfessionalDetails_RetainsValues()
    {
        var email = UniqueEmail();
        var response = await _client.PostAsync("/api/v1/auth/register", new StringContent(
            $"{{\"name\":\"Researcher\",\"email\":\"{email}\",\"password\":\"Password123\",\"occupation\":\"Architect\",\"organization\":\"Museum\"}}",
            Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await _db.Users.Find(user => user.Email == email).FirstOrDefaultAsync();
        Assert.Equal("Architect", member?.Occupation);
        Assert.Equal("Museum", member?.Organization);
    }
}
