using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

public sealed class AdminQueriesService(IHeritageTrailDb db, IEmailSender mail, ILogger<AdminQueriesService> logger)
{
    public async Task<AdminQueries> ListAsync()
    {
        var queries = await db.Queries.Find(FilterDefinition<Query>.Empty).SortByDescending(q => q.CreatedAt).ToListAsync();

        var userIds = queries.Select(q => q.UserId).Distinct().ToList();
        var users = userIds.Count == 0
            ? new List<User>()
            : await db.Users.Find(u => userIds.Contains(u.Id)).ToListAsync();
        return new AdminQueries { Queries = queries, Users = users };
    }

    public async Task<EditResult> ReplyAsync(string id, string? reply)
    {
        var query = await db.Queries.Find(q => q.Id == id).FirstOrDefaultAsync();
        if (query is null) return EditResult.Missing;

        var answer = (reply ?? "").Trim();
        if (answer.Length == 0)
            return EditResult.Error("Write a reply before saving.");
        if (answer.Length > InputRules.MaxReplyLength)
            return EditResult.Error($"Reply must be {InputRules.MaxReplyLength} characters or fewer.");

        await db.Queries.UpdateOneAsync(
            q => q.Id == id,
            Builders<Query>.Update
                .Set(q => q.Reply, answer)
                .Set(q => q.Status, DomainContracts.QueryAnswered)
                .Set(q => q.RepliedAt, DateTime.UtcNow));

        var user = await db.Users.Find(u => u.Id == query.UserId).FirstOrDefaultAsync();
        if (user is not null)
        {
            try
            {
                await mail.SendAsync(user.Email, $"Reply: {query.Subject}",
                    $"Hello {user.Name},\n\nYou asked: {query.Subject}\n\nOur reply:\n{answer}\n\nHeritageTrail");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed to email reply notification for query {QueryId}", id);
                return EditResult.Error("Reply saved to the member's account, but the email notification could not be sent.");
            }
        }

        return EditResult.Notice("Reply saved.");
    }
}
