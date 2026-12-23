using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HeritageTrail.Web.Application.Common;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class AccountSettingsTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private const string Account = "/api/v1/account";
    private const string Profile = Account + "/profile";
    private const string Password = Account + "/password";
    private const string Me = "/api/v1/auth/me";
    private const string Original = "Password123";
    private const string Replacement = "Changed password 42!";

    private static Dictionary<string, object> Details(string email) => new()
    {
        ["expectedEmail"] = email, ["profileVersion"] = 0,
        ["name"] = "Nguyễn An", ["occupation"] = "Teacher", ["organization"] = "Museum",
        ["phone"] = "0912345678", ["address"] = "12 Garden Road"
    };

    private static object Change(string email, string current = Original, string next = Replacement) =>
        new { expectedEmail = email, currentPassword = current, newPassword = next };

    private static async Task CreateMember(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            name = "Test member", email, password = Original, occupation = "Student"
        });
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Avatar_IsPrivateResizedVersionedAndRemovable()
    {
        var email = UniqueEmail();
        using var owner = _factory.NewPeer();
        using var other = _factory.NewPeer();
        await CreateMember(owner, email);
        await CreateMember(other, UniqueEmail());
        var me = await owner.GetFromJsonAsync<JsonElement>(Me);
        Assert.False(me.GetProperty("hasAvatar").GetBoolean());
        var path = Account + "/avatar";
        var url = path + "/" + me.GetProperty("id").GetString();
        async Task<HttpStatusCode> Save(int version, string action, byte[]? bytes = null)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(email), "expectedEmail");
            form.Add(new StringContent(version.ToString()), "profileVersion");
            form.Add(new StringContent(action), "actionType");
            if (bytes != null) form.Add(new ByteArrayContent(bytes), "photo", "profile.png");
            return (await owner.PostAsync(path, form)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await Save(0, "upload", [1, 2]));
        Assert.Equal(HttpStatusCode.BadRequest, await Save(0, "upload"));
        Assert.Equal(HttpStatusCode.OK, await Save(0, "upload", PixelPng));
        Assert.Equal(HttpStatusCode.Conflict, await Save(0, "remove"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
        using var response = await owner.GetAsync(url);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        using var bitmap = SkiaSharp.SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal((192, 192), (bitmap.Width, bitmap.Height));
        Assert.True((await owner.GetFromJsonAsync<JsonElement>(Me)).GetProperty("hasAvatar").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, await Save(1, "remove"));
        var profile = (await owner.GetFromJsonAsync<JsonElement>(Account)).GetProperty("profile");
        Assert.False(profile.GetProperty("hasAvatar").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Settings_RequireAuthenticationAndRejectFormsForAnotherAccount()
    {
        var email = UniqueEmail();
        var other = UniqueEmail();
        using var owner = _factory.NewPeer();
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.PostAsJsonAsync(Profile, Details(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.PostAsJsonAsync(Password, Change(email))).StatusCode);
        await CreateMember(owner, email);
        using var peer = _factory.NewPeer();
        await CreateMember(peer, other);

        Assert.Equal(HttpStatusCode.Conflict, (await peer.PostAsJsonAsync(Profile, Details(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await peer.PostAsJsonAsync(Password, Change(email))).StatusCode);
        var before = await owner.GetFromJsonAsync<JsonElement>(Account);
        Assert.Equal(0, before.GetProperty("profile").GetProperty("profileVersion").GetInt32());
        var request = Details(email);
        request["role"] = "admin";
        request["email"] = other;
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(Profile, request)).StatusCode);
        var me = await owner.GetFromJsonAsync<JsonElement>(Me);
        Assert.Equal("Nguyễn An", me.GetProperty("name").GetString());
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Equal("user", me.GetProperty("role").GetString());
        var profile = (await owner.GetFromJsonAsync<JsonElement>(Account)).GetProperty("profile");
        foreach (var field in new[] { "name", "occupation", "organization", "phone", "address" })
            Assert.Equal((string)request[field], profile.GetProperty(field).GetString());
        Assert.Equal(1, profile.GetProperty("profileVersion").GetInt32());
        Assert.DoesNotContain("0912345678", await peer.GetStringAsync(Account));
        Assert.DoesNotContain("12 Garden Road", await owner.GetStringAsync(Me));
    }

    [Fact]
    public async Task Profile_RejectsInvalidFieldsAndAllowsOnlyOneConcurrentSave()
    {
        var email = UniqueEmail();
        using var owner = _factory.NewPeer();
        await CreateMember(owner, email);
        foreach (var field in new[] { "name", "occupation", "organization", "phone", "address" })
        {
            var tooLong = Details(email);
            tooLong[field] = new string('a', FieldLimits.Max("/register", field) + 1);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Profile, tooLong)).StatusCode);
        }
        foreach (var field in new[] { "name", "occupation" })
        {
            var blank = Details(email);
            blank[field] = "   ";
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Profile, blank)).StatusCode);
        }
        using var peer = _factory.NewPeer();
        (await HttpApi.LoginAsync(peer, email, Original)).EnsureSuccessStatusCode();
        var second = Details(email);
        second["occupation"] = "Architect";
        var results = await Task.WhenAll(owner.PostAsJsonAsync(Profile, Details(email)), peer.PostAsJsonAsync(Profile, second));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var winner = results[0].IsSuccessStatusCode ? owner : peer;
        var saved = (await winner.GetFromJsonAsync<JsonElement>(Account)).GetProperty("profile");
        Assert.Equal(results[0].IsSuccessStatusCode ? "Teacher" : "Architect", saved.GetProperty("occupation").GetString());
        Assert.Equal(1, saved.GetProperty("profileVersion").GetInt32());
    }

    [Fact]
    public async Task Password_RequiresCurrentSecretAndRevokesOtherSessions()
    {
        var email = UniqueEmail();
        using var owner = _factory.NewPeer();
        await CreateMember(owner, email);
        using var peer = _factory.NewPeer();
        (await HttpApi.LoginAsync(peer, email, Original)).EnsureSuccessStatusCode();
        foreach (var attempt in new[] {
            Change(email, current: "Wrong secret"), Change(email, next: "short"),
            Change(email, next: Original), Change(email, next: new string('a', FieldLimits.Max("/register", "password") + 1))
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Password, attempt)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await peer.GetAsync(Account)).StatusCode);

        var changed = await owner.PostAsJsonAsync(Password, Change(email));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await peer.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await peer.GetAsync(Me)).StatusCode);
        var responses = await changed.BodyAsync() + await owner.GetStringAsync(Account) + await owner.GetStringAsync(Me);
        Assert.DoesNotContain("passwordHash", responses, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Original, responses);
        Assert.DoesNotContain(Replacement, responses);
        Assert.Equal(HttpStatusCode.Unauthorized, (await HttpApi.LoginAsync(peer, email, Original)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await HttpApi.LoginAsync(peer, email, Replacement)).StatusCode);
    }
}
