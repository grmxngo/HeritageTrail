using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

public sealed class AdminQueriesService(IHeritageTrailDb db, IEmailSender mail, EnvironmentConfig env, ILogger<AdminQueriesService> logger)
{
    /// <summary>Loads the questions, the longest waiting first and the answered ones last, with the members who asked them.</summary>
    public async Task<AdminQueries> ListAsync()
    {
        var queries = await db.Queries.Find(FilterDefinition<MemberQuery>.Empty).SortByDescending(q => q.CreatedAt).ToListAsync();
        var open = queries.Where(q => q.Status == DomainContracts.QueryOpen).Reverse();
        queries = [.. open, .. queries.Where(q => q.Status != DomainContracts.QueryOpen)];

        var userIds = queries.Select(q => q.UserId).Distinct().ToList();
        var users = userIds.Count == 0
            ? new List<User>()
            : await db.Users.Find(u => userIds.Contains(u.Id))
                .Project(u => new User { Id = u.Id, Name = u.Name, AccountSeenAt = u.AccountSeenAt })
                .ToListAsync();
        return new AdminQueries { Queries = queries, Users = users.ToDictionary(u => u.Id) };
    }

    /// <summary>Saves a reply. The revision stops one administrator from overwriting the reply of another.</summary>
    public async Task<EditResult> ReplyAsync(string id, string? reply, long? revision)
    {
        var query = await db.Queries.Find(q => q.Id == id).FirstOrDefaultAsync();
        if (query is null) return EditResult.Missing;

        var answer = (reply ?? "").Trim();
        if (answer.Length == 0)
            return EditResult.Error("Write a reply before saving.");
        if (answer.Length > InputRules.MaxReplyLength)
            return EditResult.Error($"Reply must be {InputRules.MaxReplyLength} characters or fewer.");

        // Only the winning revision is allowed to send a notification.
        var target = Builders<MemberQuery>.Filter.Eq(q => q.Id, id) & EditRevision.Matches<MemberQuery>(revision);
        var saved = await db.Queries.UpdateOneAsync(target,
            Builders<MemberQuery>.Update
                .Inc(q => q.Revision, 1)
                .Set(q => q.Reply, answer)
                .Set(q => q.Status, DomainContracts.QueryAnswered)
                .Set(q => q.RepliedAt, DateTime.UtcNow));

        if (saved.MatchedCount == 0) return EditResult.Conflict;

        var user = await db.Users.Find(u => u.Id == query.UserId).Project(u => new { u.Email }).FirstOrDefaultAsync();
        if (user is null)
            return EditResult.Error("Reply saved, but the account no longer exists. No notification was sent.");

        const string uncertainDelivery = "Reply saved. Email delivery could not be confirmed. Check the sender’s Sent folder before sending another reply.";
        try
        {
            // The address may be unverified or have changed while the member was asking.
            var receipt = await mail.SendAsync(user.Email, "HeritageTrail — A reply is ready",
                $"Sign in to your HeritageTrail account to read the reply to your query.\n\n{env.PublicSiteUrl}/account\n\nIf you did not ask a question, you can ignore this email.");
            if (receipt == DomainContracts.MailAccepted)
                return EditResult.Notice("Reply saved. The mail server accepted the notification. Inbox delivery is not confirmed.");
            return EditResult.Error(uncertainDelivery);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Failed to email reply notification for query {QueryId} ({Reason})", id, ex.GetType().Name);
            return EditResult.Error(ex is DeliveryRejectedException || !mail.Configured
                ? "Reply saved to the member's account, but the email notification could not be sent."
                : uncertainDelivery);
        }
    }
}
