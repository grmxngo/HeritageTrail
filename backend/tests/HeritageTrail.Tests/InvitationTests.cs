using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Sites;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Controllers.Api;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;
using Xunit.Abstractions;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class InvitationTests(TestAppFactory factory, ITestOutputHelper log) : IntegrationTest(factory)
{
    [Fact]
    public async Task Invite_AcceptedEmail_RecordsStatusAndIncludesSiteLink()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var email = UniqueEmail("friend");
        var member = await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync();
        var response = await _client.PostAsJsonAsync("/api/v1/sites/angkor-wat/invite",
            new { email, expectedMemberId = member.Id, operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(DomainContracts.MailAccepted, await response.Content.ReadAsStringAsync());
        var invitation = await _db.Invitations.Find(item => item.ToEmail == email).FirstOrDefaultAsync();
        Assert.NotNull(invitation);
        Assert.Equal(DomainContracts.MailAccepted, invitation.Status);
        var sent = Assert.Single(_factory.Mail.Messages, m => m.To == email);
        Assert.Contains("http://127.0.0.1:3200/sites/angkor-wat", sent.Body);
    }

    [Fact]
    public async Task Invite_InvalidEmail_SkipsHistory()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var before = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);

        var member = await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync();
        var resp = await _client.PostAsJsonAsync("/api/v1/sites/angkor-wat/invite",
            new { email = "not-an-email", expectedMemberId = member.Id, operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        var after = await _db.Invitations.CountDocumentsAsync(FilterDefinition<Invitation>.Empty);
        Assert.Equal(before, after);
    }

    private sealed class FailingEmailSender : IEmailSender
    {
        public Task<string> SendAsync(string to, string subject, string body) =>
            throw new DeliveryRejectedException("Simulated rejection before submission");
    }

    [Fact]
    public async Task Invite_DeliveryFailure_Returns503AndRecordsStatus()
    {
        var member = await _db.Users.Find(u => u.Email == TestAppFactory.MemberEmail).SingleAsync();
        var env = _factory.Services.GetRequiredService<EnvironmentConfig>();
        var service = new InvitationService(_db, new FailingEmailSender(), env, NullLogger<InvitationService>.Instance);
        var controller = new SitesApiController(new SitesService(_db), service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, member.Id),
                        new Claim(ClaimTypes.Name, member.Name),
                        new Claim(ClaimTypes.Role, member.Role)
                    }, "Test"))
                }
            }
        };

        var recipient = $"failed-{Guid.NewGuid():N}@example.test";
        try
        {
            var action = await controller.Invite("petra", new InvitationService.InviteRequest(recipient, member.Id, Guid.NewGuid()));
            var objectResult = Assert.IsType<ObjectResult>(action);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);

            var recorded = await _db.Invitations.Find(i => i.ToEmail == recipient).SingleOrDefaultAsync();
            Assert.NotNull(recorded);
            Assert.Equal("delivery-failed", recorded.Status);
        }
        finally
        {
            await _db.Invitations.DeleteManyAsync(i => i.ToEmail == recipient);
        }
    }

    [Fact]
    public async Task Invite_ChangedSender_BlocksOpenTab()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var email = UniqueEmail("stale");
        var response = await _client.PostAsJsonAsync("/api/v1/sites/petra/invite", new { email, expectedMemberId = "other" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain(_factory.Mail.Messages, m => m.To == email);
        Assert.False(await _db.Invitations.Find(i => i.ToEmail == email).AnyAsync());
    }

    [Fact]
    public async Task Invite_MissingIdentity_SkipsSendAndHistory()
    {
        await HttpApi.LoginAsync(_client, TestAppFactory.MemberEmail, TestAppFactory.MemberPassword);
        var email = UniqueEmail("omitted");
        var response = await _client.PostAsJsonAsync("/api/v1/sites/petra/invite", new { email });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(_factory.Mail.Messages, m => m.To == email);
        Assert.False(await _db.Invitations.Find(i => i.ToEmail == email).AnyAsync());
    }

    [Fact]
    public async Task Invite_FailedHistoryWrite_RetriesWithoutDuplicateEmail()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<InvitationService>();
        var member = await TestMemberIdAsync();
        var email = UniqueEmail();
        var operation = Guid.NewGuid();
        Task<OperationResult> Send() => service.Invite("angkor-wat", new(email, member, operation), member, "Reader");
        int Sent() => _factory.Mail.Messages.Count(m => m.To == email);
        Task<long> Rows() => _db.Invitations.CountDocumentsAsync(i => i.ToEmail == email);
        // Materialize the collection before using the same fault mechanism as DeletionRecoveryTests.
        var sentinel = new Invitation { FromUserId = member, ToEmail = UniqueEmail() };
        await _db.Invitations.InsertOneAsync(sentinel);
        var database = _db.Invitations.Database;
        Assert.StartsWith("heritagetrail_test_", database.DatabaseNamespace.DatabaseName);
        Task<BsonDocument> Validator(BsonDocument rule) => database.RunCommandAsync<BsonDocument>(
            new BsonDocument { { "collMod", "invitations" }, { "validator", rule } });
        try
        {
            await Validator(new BsonDocument("_id", new BsonDocument("$exists", false)));
            var error = await Record.ExceptionAsync(async () => { await Send(); });
            if (error != null) Assert.Contains("validation", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, Sent());
            log.WriteLine($"first error={error?.GetType().Name}, accepted={Sent()}, history={await Rows()}");
        }
        finally { await Validator(new BsonDocument()); }
        var retry = await Send();
        log.WriteLine($"retry={retry.Outcome}, accepted={Sent()}, history={await Rows()}");
        Assert.Equal(1, Sent());
        Assert.Equal(1L, await Rows());
    }

    [Fact]
    public async Task Invite_FailedAcceptanceUpdate_BlocksDuplicateSend()
    {
        var db = _db.Invitations.Database;
        Assert.StartsWith("heritagetrail_test_", db.DatabaseNamespace.DatabaseName);
        var email = UniqueEmail();
        var member = await TestMemberIdAsync();
        var op = Guid.NewGuid();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<InvitationService>();
        Task<OperationResult> Send(Guid key) => service.Invite("petra", new(email, member, key), member, "Reader");
        Task<BsonDocument> Validate(BsonDocument rule) => db.RunCommandAsync<BsonDocument>(
            new BsonDocument { { "collMod", "invitations" }, { "validator", rule } });
        try
        {
            await Validate(new BsonDocument("Status", new BsonDocument("$ne", DomainContracts.MailAccepted)));
            await Assert.ThrowsAnyAsync<MongoException>(() => Send(op));
        }
        finally { await Validate(new()); }
        Assert.Equal(Outcome.Unavailable, (await Send(op)).Outcome);
        Assert.Equal(Outcome.Unavailable, (await Send(Guid.NewGuid())).Outcome);
        Assert.Equal(DomainContracts.MailUnconfirmed, (await _db.Invitations.Find(x => x.ToEmail == email).SingleAsync()).Status);
        Assert.Single(_factory.Mail.Messages, x => x.To == email);

        // While it may still be on its way the place stays. Later the member can try again and the place can go.
        var admin = scope.ServiceProvider.GetRequiredService<AdminSitesService>();
        var place = new HeritageSite { Name = "Invited place", Slug = "invited-" + Guid.NewGuid().ToString("N") };
        await _db.Sites.InsertOneAsync(place);
        await _db.Invitations.InsertOneAsync(new Invitation { SiteId = place.Id, FromUserId = member, ToEmail = email, Status = DomainContracts.MailUnconfirmed });
        Assert.NotEqual(Outcome.Success, (await admin.DeleteAsync(place.Id, 0)).Result.Outcome);
        await _db.Invitations.UpdateManyAsync(i => i.ToEmail == email,
            Builders<Invitation>.Update.Set(i => i.SentAt, DateTime.UtcNow - InvitationService.SendWindow - TimeSpan.FromSeconds(1)));
        Assert.Equal(Outcome.Success, (await admin.DeleteAsync(place.Id, 0)).Result.Outcome);
        Assert.Equal(Outcome.Success, (await Send(Guid.NewGuid())).Outcome);
    }

    [Fact]
    public async Task Invite_ConcurrentSends_SendsOncePerOperation()
    {
        var email = UniqueEmail();
        var member = await TestMemberIdAsync();
        var op = Guid.NewGuid();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<InvitationService>();
        Task<OperationResult> Send(Guid key, string address) =>
            service.Invite("petra", new(address, member, key), member, "Reader");
        await Task.WhenAll(Send(op, email), Send(op, email));
        Assert.Equal(Outcome.Success, (await Send(op, email)).Outcome);
        Assert.Equal(Outcome.Invalid, (await Send(op, UniqueEmail())).Outcome);
        Assert.Single(_factory.Mail.Messages, x => x.To == email);
        // The friend has the mail already. After a week the member can invite them again.
        Assert.Equal(Outcome.Invalid, (await Send(Guid.NewGuid(), email)).Outcome);
        await _db.Invitations.UpdateManyAsync(i => i.ToEmail == email,
            Builders<Invitation>.Update.Set(i => i.SentAt, DateTime.UtcNow - InvitationService.RepeatAfter - TimeSpan.FromMinutes(1)));
        Assert.Equal(Outcome.Success, (await Send(Guid.NewGuid(), email)).Outcome);
        Assert.Equal(2, _factory.Mail.Messages.Count(x => x.To == email));
    }

    [Fact]
    public async Task Invite_DailyLimitReached_SendsNothing()
    {
        var member = "quota-" + Guid.NewGuid().ToString("N");
        var email = UniqueEmail();
        var today = Enumerable.Range(0, InvitationService.DailyLimit).Select(_ =>
            new Invitation { FromUserId = member, ToEmail = UniqueEmail(), OperationId = Guid.NewGuid().ToString("N"), Status = DomainContracts.MailAccepted }).ToList();
        await _db.Invitations.InsertManyAsync(today);
        try
        {
            using var scope = _factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<InvitationService>();
            Task<OperationResult> Send() => service.Invite("petra", new(email, member, Guid.NewGuid()), member, "Reader");
            Assert.Equal(Outcome.Invalid, (await Send()).Outcome);
            Assert.DoesNotContain(_factory.Mail.Messages, x => x.To == email);

            // One that never left does not count.
            await _db.Invitations.UpdateOneAsync(i => i.Id == today[1].Id, Builders<Invitation>.Update.Set(i => i.Status, DomainContracts.MailFailed));
            Assert.Equal(Outcome.Success, (await Send()).Outcome);
            await _db.Invitations.UpdateManyAsync(i => i.FromUserId == member && i.ToEmail == email, Builders<Invitation>.Update.Set(i => i.ToEmail, UniqueEmail()));

            // Yesterday's invitations no longer count.
            await _db.Invitations.UpdateOneAsync(i => i.Id == today[0].Id,
                Builders<Invitation>.Update.Set(i => i.SentAt, DateTime.UtcNow.AddHours(-25)));
            Assert.Equal(Outcome.Success, (await Send()).Outcome);
        }
        finally { await _db.Invitations.DeleteManyAsync(i => i.FromUserId == member); }
    }
}
