using HeritageTrail.Web.Application.Accounts;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Contact;
using MongoDB.Driver;
using Xunit;
using Xunit.Abstractions;

namespace HeritageTrail.Tests;

[Collection(nameof(IntegrationTest))]
public sealed class MessageSubmissionTests(TestAppFactory factory, ITestOutputHelper log) : IntegrationTest(factory)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SubmitMessage_LostResponse_RetrySavesOnce(bool member)
    {
        var operation = Guid.NewGuid();
        var key = operation.ToString("N");
        var user = await TestMemberIdAsync();
        var account = new AccountService(_db);
        var contact = new ContactService(_db);
        var address = UniqueEmail();
        Task<OperationResult> Submit() => member
            ? account.CreateQuery(new(key, "Where should I meet the guide?", operation), user)
            : contact.Send(new("Reader",address,key,operation));
        Task<long> Rows() => member
            ? _db.Queries.CountDocumentsAsync(q => q.Subject == key)
            : _db.ContactMessages.CountDocumentsAsync(m => m.Message == key);
        Assert.Equal(Outcome.Success, (await Submit()).Outcome);
        var original = await Rows();
        Assert.Equal(Outcome.Success, (await Submit()).Outcome);
        var retried = await Rows();
        log.WriteLine($"member={member}, first={original}, after retry={retried}");
        Assert.Equal(1L, retried);
    }

    [Fact]
    public async Task SubmitMessage_ConcurrentRequests_PreservesOriginalPayload()
    {
        var member = await TestMemberIdAsync();
        var op = Guid.NewGuid();
        var email = UniqueEmail();
        var account = new AccountService(_db);
        var contact = new ContactService(_db);
        Task<OperationResult> Ask(string text, Guid id) => account.CreateQuery(new(email, text, id), member);
        Task<OperationResult> Write(string text, Guid id) => contact.Send(new("Reader",email,text,id));
        foreach (var submit in new Func<string, Guid, Task<OperationResult>>[] { Ask, Write })
        {
            var results = await Task.WhenAll(submit("Question", op), submit("Question", op));
            Assert.All(results, x => Assert.Equal(Outcome.Success, x.Outcome));
            Assert.Equal(Outcome.Conflict, (await submit("Changed", op)).Outcome);
            Assert.Equal(Outcome.Invalid, (await submit("Question", Guid.Empty)).Outcome);
            Assert.Equal(Outcome.Success, (await submit("Question", Guid.NewGuid())).Outcome);
        }
        Assert.Equal(2, await _db.ContactMessages.CountDocumentsAsync(m => m.Email == email));
        Assert.Equal(2, await _db.Queries.CountDocumentsAsync(q => q.Subject == email));
    }
}
