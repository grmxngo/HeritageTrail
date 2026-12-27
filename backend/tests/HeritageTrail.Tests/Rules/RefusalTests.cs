using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Authentication;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

/// <summary>Requests the site has to refuse, or failures it has to survive, and what is left behind afterwards.</summary>
[Collection(nameof(IntegrationTest))]
public sealed class RefusalTests(TestAppFactory factory) : IntegrationTest(factory)
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>The mail server stops answering after it received the message, so nobody knows whether it was sent.</summary>
    private sealed class SilentMail : IEmailSender
    {
        public int Calls;
        public Task<string> SendAsync(string to, string subject, string body)
        {
            Interlocked.Increment(ref Calls);
            throw new TimeoutException();
        }
    }

    private sealed class NoMail : IEmailSender
    {
        public bool Configured => false;
        public Task<string> SendAsync(string to, string subject, string body) => throw new InvalidOperationException("Not set up.");
    }

    private InvitationService Invitations(IEmailSender? mail = null) => new(_db, mail ?? _factory.Mail,
        _factory.Services.GetRequiredService<EnvironmentConfig>(), NullLogger<InvitationService>.Instance);

    [Fact]
    public async Task Invite_UnknownPlaceOrMissingOperation_SendsNothing()
    {
        var member = await TestMemberIdAsync();
        var email = UniqueEmail("friend");
        Assert.Equal(Outcome.Missing, (await Invitations().Invite("no-such-place", new(email, member, Guid.NewGuid()), member, "Reader")).Outcome);
        Assert.Equal(Outcome.Invalid, (await Invitations().Invite("petra", new(email, member, Guid.Empty), member, "Reader")).Outcome);
        Assert.Equal(Outcome.Invalid, (await Invitations().Invite("petra", new("  ", member, Guid.NewGuid()), member, "Reader")).Outcome);
        Assert.DoesNotContain(_factory.Mail.Messages, m => m.To == email);
        Assert.False(await _db.Invitations.Find(i => i.ToEmail == email).AnyAsync());
    }

    [Fact]
    public async Task Invite_MailServerWentSilent_IsNotSentTwiceByPressingAgain()
    {
        var member = await TestMemberIdAsync();
        var email = UniqueEmail("silent");
        var mail = new SilentMail();
        try
        {
            var operation = Guid.NewGuid();
            foreach (var press in new[] { operation, operation, Guid.NewGuid() })
                Assert.Equal(Outcome.Unavailable, (await Invitations(mail).Invite("petra", new(email, member, press), member, "Reader")).Outcome);
            Assert.Equal(1, mail.Calls);
            Assert.Equal(DomainContracts.MailUnconfirmed, (await _db.Invitations.Find(i => i.ToEmail == email).SingleAsync()).Status);
        }
        finally { await _db.Invitations.DeleteManyAsync(i => i.ToEmail == email); }
    }

    [Fact]
    public async Task ForgotPassword_MailNotSetUp_SaysSoInsteadOfPromisingAMail()
    {
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(new NoMail());
        }));
        using var visitor = host.CreateClient();
        using var response = await visitor.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = TestAppFactory.MemberEmail });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("No reset link was sent", await response.BodyAsync());
        Assert.Null((await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync()).ResetTokenHash);
    }

    [Fact]
    public async Task ForgotPassword_ManyAddressesFromOnePlace_IsStopped()
    {
        using var visitor = _factory.WithWebHostBuilder(_ => { }).CreateClient();
        Task<HttpResponseMessage> Ask() => visitor.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = UniqueEmail("nobody") });
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) Assert.Equal(HttpStatusCode.OK, (await Ask()).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ask()).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_GuessingTheCurrentOne_IsStoppedEvenForTheRightOne()
    {
        var email = UniqueEmail();
        using var member = _factory.WithWebHostBuilder(_ => { }).CreateClient();
        (await member.PostAsJsonAsync("/api/v1/auth/register",
            new { name = "Member", email, password = "Password123", occupation = "Student" })).EnsureSuccessStatusCode();
        Task<HttpResponseMessage> Change(string current) => member.PostAsJsonAsync("/api/v1/account/password",
            new { expectedEmail = email, currentPassword = current, newPassword = "Another-Pass-456" });
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) Assert.Equal(HttpStatusCode.BadRequest, (await Change("Wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Change("Password123")).StatusCode);
    }

    [Fact]
    public void Throttle_ManyOldAddresses_AreForgottenButARunningBlockStays()
    {
        var clock = new ManualClock();
        var throttle = new LoginThrottle(clock);
        for (var i = 0; i < 1001; i++) throttle.TryBegin($"old-{i}@test.local", null);
        clock.Now += LoginThrottle.Window - TimeSpan.FromMinutes(1);
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) throttle.TryBegin("target@test.local", null);
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.True(throttle.TryBegin("old-0@test.local", null));
        Assert.False(throttle.TryBegin("target@test.local", null));
    }

    [Fact]
    public async Task Withdraw_AfterCheckIn_IsRefusedUntilItIsUndone()
    {
        var member = await TestMemberIdAsync();
        var start = DateTime.UtcNow.Date.AddDays(2);
        var ev = new Event { Title = "Gate walk", Slug = Guid.NewGuid().ToString("N"), Venue = "Gate", Itinerary = ["Gate"], StartDate = start, EndDate = start.AddHours(1) };
        await _db.Events.InsertOneAsync(ev);
        await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = member, CheckedInAt = DateTime.UtcNow });
        try
        {
            var service = new EventsService(_db, TimeProvider.System);
            Task<OperationResult> Withdraw() => service.SetInterest(ev.Slug, member, false, ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion);
            Assert.Equal(Outcome.Invalid, (await Withdraw()).Outcome);
            Assert.True(await _db.Interests.Find(i => i.EventId == ev.Id).AnyAsync());
            await _db.Interests.UpdateOneAsync(i => i.EventId == ev.Id, Builders<EventInterest>.Update.Unset(i => i.CheckedInAt));
            Assert.Equal(Outcome.Success, (await Withdraw()).Outcome);
            Assert.False(await _db.Interests.Find(i => i.EventId == ev.Id).AnyAsync());
        }
        finally
        {
            await _db.Interests.DeleteManyAsync(i => i.EventId == ev.Id);
            await _db.Events.DeleteOneAsync(e => e.Id == ev.Id);
        }
    }

    [Theory]
    [InlineData("not-an-id", "0123456789abcdef01234567", "true")]
    [InlineData("0123456789abcdef01234567", "not-an-id", "true")]
    [InlineData("0123456789abcdef01234567", "0123456789abcdef01234567", "perhaps")]
    [InlineData("0123456789abcdef01234567", "0123456789abcdef01234567", null)]
    public async Task Attendance_DamagedForm_IsABadRequest(string programme, string registration, string? present)
    {
        var admin = await _factory.AdminAsync();
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await Http.TokenAsync(admin, "/admin/sites/new"), ["registration"] = registration
        };
        if (present is not null) form["present"] = present;
        using var response = await admin.PostAsync($"/coordinator/{programme}/attendance", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // The message cookie is written by the browser, so it can hold anything.
    [Theory]
    [InlineData("%%%")]
    [InlineData("eyJOb3RpY2UiOiJGYWtlIG5vdGljZSJ9")] // Plain JSON from the old cookie format.
    [InlineData("bm90IGpzb24")]
    [InlineData("bnVsbA")]
    public async Task DamagedMessageCookie_StillOpensThePage(string value)
    {
        using var visitor = _factory.WithWebHostBuilder(_ => { }).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var login = await HttpApi.LoginAsync(visitor, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword);
        var session = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(DomainContracts.AuthCookieName)).Split(';')[0];
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin/categories");
        request.Headers.Add("Cookie", $"{session}; ht.flash={value}");
        using var response = await visitor.SendAsync(request);
        Assert.DoesNotContain("Fake notice", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task StaffPage_UnexpectedFailure_LeadsToThePlainErrorPage()
    {
        using var broken = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<AdminMembersService>(_ => throw new InvalidOperationException("secret connection text"))));
        using var admin = broken.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        (await HttpApi.LoginAsync(admin, TestAppFactory.AdminEmail, TestAppFactory.AdminPassword)).EnsureSuccessStatusCode();
        using var response = await admin.GetAsync("/admin/members");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/error/500", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("secret", await (await admin.GetAsync("/error/500")).BodyAsync());
    }

    [Theory]
    [InlineData("photo.png")]
    [InlineData("photo.jpg")]
    public async Task Photo_CutOffHalfway_IsRefused(string name)
    {
        using var bitmap = new SkiaSharp.SKBitmap(640, 400);
        for (var y = 0; y < 400; y++)
            for (var x = 0; x < 640; x++) bitmap.SetPixel(x, y, new SkiaSharp.SKColor((byte)(x * y), (byte)(x + y), (byte)(x ^ y)));
        using var file = bitmap.Encode(name.EndsWith("png") ? SkiaSharp.SKEncodedImageFormat.Png : SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
        var half = file.ToArray()[..(int)(file.Size / 2)];
        var (image, error) = await AssetRules.PrepareAsync(new FormFile(new MemoryStream(half), 0, half.Length, "photo", name));
        Assert.Null(image);
        Assert.Equal("The image is incomplete or damaged.", error);
    }

    [Fact]
    public async Task NewSite_SecondPhotoBroken_LeavesNoSiteAndNoUploadedFile()
    {
        static FormFile File(byte[] bytes, string name) => new(new MemoryStream(bytes), 0, bytes.Length, "photo", name);
        static PhotoInput Note() => new() { Description = "The market hall", Credit = "Staff", Source = "Own work" };
        var before = _factory.Assets.Objects.Keys.ToHashSet();
        var slug = "broken-" + Guid.NewGuid().ToString("N");
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<AdminSitesService>().SaveAsync(new SiteInput
        {
            Name = "Market hall", Slug = slug, Location = "York", CountryCode = "GB", Category = "Temples",
            HistoricalBackground = "Built in 1400", ArchitectureSignificance = "Stone arches", CulturalBackground = "A meeting point",
            Photos = [File(PixelPng, "good.png"), File([1, 2, 3], "bad.png")], NewNotes = [Note(), Note()]
        });
        Assert.Equal((Outcome.Invalid, nameof(SiteInput.Photos)), (result.Outcome, result.Field));
        Assert.Contains("bad.png", result.Message);
        Assert.False(await _db.Sites.Find(s => s.Slug == slug).AnyAsync());
        Assert.Empty(_factory.Assets.Objects.Keys.Except(before));
    }

    [Fact]
    public async Task Programme_AddressOfADeletedOne_CannotBeReused()
    {
        var slug = "retired-" + Guid.NewGuid().ToString("N");
        EventInput Input() => new()
        {
            Title = "Gate walk", Slug = slug, Type = "walk", Venue = "Gate", Description = "Walk", ItineraryText = "Gate",
            TimeZone = "UTC", StartDate = "2030-03-02T11:00", EndDate = "2030-03-02T12:00"
        };
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<AdminEventsService>();
        Assert.Equal(Outcome.Success, (await service.SaveAsync(Input())).Outcome);
        var saved = await _db.Events.Find(e => e.Slug == slug).SingleAsync();
        await service.DeleteAsync(saved.Id, saved.Revision);
        Assert.False(await _db.Events.Find(e => e.Slug == slug).AnyAsync());
        var again = await service.SaveAsync(Input());
        Assert.Contains("This address was retired", again.Message);
        Assert.False(await _db.Events.Find(e => e.Slug == slug).AnyAsync());
    }

    // This poster is a crop of a site photograph and is registered under that photograph.
    [Theory]
    [InlineData(MediaUse.Poster, true)]
    [InlineData(MediaUse.Photograph, false)]
    public async Task ProgrammeCrop_CanOnlyBeAPoster(MediaUse use, bool allowed)
    {
        var media = _factory.Services.GetRequiredService<PublicationMedia>();
        Assert.Equal(allowed, await media.AvailableAsync("/images/events/mughal-marble-talk.jpg", use));
        Assert.False(await media.AvailableAsync("/images/events/no-such-poster.jpg", use));
    }
}
