using System.Net;
using System.Net.Http.Json;
using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using Xunit;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class InboxTests(TestAppFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task MemberPagesFilterBeforePagingAndKeepNamesWithAccentsSearchable()
    {
        var service = new AdminMembersService(_db);
        const string role = DomainContracts.CoordinatorRole;
        var before = await service.ListAsync(null, "locked", role);
        var marker = Guid.NewGuid().ToString("N");
        var users = Enumerable.Range(0, 27).Select(i => new User
        {
            Name = $"Trần Quân {marker}", Email = UniqueEmail(), Role = role, LockedAt = DateTime.UtcNow
        }).ToList();
        var ids = users.Select(u => u.Id).ToList();
        try
        {
            await _db.Users.InsertManyAsync(users);
            var first = await service.ListAsync(null, "locked", role, 0);
            Assert.Equal(before.Total + users.Count, first.Total);
            Assert.Equal(1, first.Page);
            Assert.Equal(25, first.Members.Count);
            var last = await service.ListAsync(null, "locked", role, int.MaxValue);
            Assert.Equal(first.Pages, last.Page);
            Assert.Empty(first.Members.Select(u => u.Id).Intersect(last.Members.Select(u => u.Id)));
            var search = await service.ListAsync("quan tran " + marker, "locked", role, 2);
            Assert.Equal(27, search.Total);
            Assert.Equal(ids.Order().Skip(25), search.Members.Select(u => u.Id));
            Assert.Empty((await service.ListAsync(marker, "open", role)).Members);
        }
        finally { await _db.Users.DeleteManyAsync(u => ids.Contains(u.Id)); }
    }

    [Fact]
    public async Task VerificationIsBoundToTheSignedInAccountAndConsumedOnce()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);
        Assert.Contains("\"emailVerified\":false", await _client.GetStringAsync("/api/v1/account"));
        const string root = "/api/v1/account/verification/";
        var request = new { expectedEmail = email };
        (await _client.PostAsJsonAsync(root + "send", request)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _client.PostAsJsonAsync(root + "send", request)).StatusCode);
        var code = _factory.Mail.Messages.Single(m => m.To == email).Body.Split("code: ")[1][..8];
        Task<HttpResponseMessage> Confirm(string address, string digits) =>
            _client.PostAsJsonAsync(root + "confirm", new { expectedEmail = address, code = digits });
        Assert.Equal(HttpStatusCode.Conflict, (await Confirm(UniqueEmail(), code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, code == "00000000" ? "11111111" : "00000000")).StatusCode);
        (await Confirm(email, code)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(email, code)).StatusCode);
        var user = await _db.Users.Find(x => x.Email == email).SingleAsync();
        Assert.Null(user.VerificationHash);
        Assert.NotNull(user.EmailVerifiedAt);
        Assert.Contains("\"emailVerified\":true", await _client.GetStringAsync("/api/v1/account"));
    }

    [Fact]
    public async Task ContactReplyIsSentOnceEvenWithTwoAdmins()
    {
        var msg = new ContactMessage { Name = "A visitor", Email = UniqueEmail(), Message = "Opening hours?" };
        await _db.ContactMessages.InsertOneAsync(msg);
        var service = new AdminContactService(_db);
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => service.ReplyAsync(msg.Id, "Open today", 0, _factory.Mail)));
        Assert.Single(results, r => r.Outcome == Outcome.Success);
        Assert.Single(results, r => r.Outcome == Outcome.Conflict);
        Assert.Single(_factory.Mail.Messages, m => m.To == msg.Email);
        Assert.NotNull((await service.FindMessageAsync(msg.Id))!.HandledAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContactFailureRetainsDraftAndOnlyDefiniteRejectionAllowsImmediateRetry(bool rejected)
    {
        var msg = new ContactMessage { Email = UniqueEmail(), Message = "Question" };
        await _db.ContactMessages.InsertOneAsync(msg);
        var service = new AdminContactService(_db);
        _factory.Mail.FailNext[msg.Email] = rejected ? new DeliveryRejectedException("Rejected") : new TimeoutException();
        await service.ReplyAsync(msg.Id, "Draft", 0, _factory.Mail);
        var current = (await service.FindMessageAsync(msg.Id))!;
        Assert.Null(current.HandledAt);
        Assert.Equal("Draft", current.Reply);
        Assert.Equal(rejected ? "failed" : "unknown", current.ReplyState);
        var again = await service.ReplyAsync(msg.Id, "Retry", current.ReplyRevision, _factory.Mail);
        Assert.Equal(rejected ? Outcome.Success : Outcome.Conflict, again.Outcome);
    }
}
