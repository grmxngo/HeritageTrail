using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "Replying queries". Members raise queries from their Account page; the admin answers here, and the
/// member sees the reply on that page (a mail copy is also sent).
/// </summary>
public sealed class AdminQueriesController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;
    private readonly IEmailSender _mail;
    private readonly ILogger<AdminQueriesController> _logger;

    public AdminQueriesController(IHeritageTrailDb db, IEmailSender mail, ILogger<AdminQueriesController> logger) : base("Queries")
    {
        _db = db;
        _mail = mail;
        _logger = logger;
    }

    /// <summary>GET /admin/queries — every query, newest first, with the member who raised it.</summary>
    [HttpGet("/admin/queries")]
    public async Task<IActionResult> Queries()
    {
        var queries = await _db.Queries.Find(FilterDefinition<Query>.Empty).SortByDescending(q => q.CreatedAt).ToListAsync();

        // One query loads every member who raised one of these queries; the view looks names up by id.
        var userIds = queries.Select(q => q.UserId).Distinct().ToList();
        var users = userIds.Count == 0
            ? new List<User>()
            : await _db.Users.Find(u => userIds.Contains(u.Id)).ToListAsync();
        return View(new AdminQueries { Queries = queries, Users = users });
    }

    /// <summary>POST /admin/queries/{id}/reply — stores the reply, marks the query "Answered" and mails the member.</summary>
    [HttpPost("/admin/queries/{id}/reply")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QueryReply(string id, string? reply)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Queries));
        var query = await _db.Queries.Find(q => q.Id == id).FirstOrDefaultAsync();
        if (query is null) return RedirectToAction(nameof(Queries));

        // 1. An empty reply changes nothing; the admin is told instead of being left to guess.
        var answer = (reply ?? "").Trim();
        if (answer.Length == 0)
        {
            TempData["Error"] = "Write a reply before saving.";
            return RedirectToAction(nameof(Queries));
        }
        if (answer.Length > InputRules.MaxReplyLength)
        {
            TempData["Error"] = $"Reply must be {InputRules.MaxReplyLength} characters or fewer.";
            return RedirectToAction(nameof(Queries));
        }

        // 2. Store the reply and close the query.
        await _db.Queries.UpdateOneAsync(
            q => q.Id == id,
            Builders<Query>.Update
                .Set(q => q.Reply, answer)
                .Set(q => q.Status, DomainContracts.QueryAnswered)
                .Set(q => q.RepliedAt, DateTime.UtcNow));

        // 3. Mail a copy to the member, so the answer also reaches people who do not return to the site.
        var user = await _db.Users.Find(u => u.Id == query.UserId).FirstOrDefaultAsync();
        if (user is not null)
        {
            try
            {
                await _mail.SendAsync(user.Email, $"Reply: {query.Subject}",
                    $"Hello {user.Name},\n\nYou asked: {query.Subject}\n\nOur reply:\n{answer}\n\nHeritageTrail");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to email reply notification for query {QueryId}", id);
                TempData["Error"] = "Reply saved to the member's account, but the email notification could not be sent.";
                return RedirectToAction(nameof(Queries));
            }
        }

        TempData["Notice"] = "Reply saved.";
        return RedirectToAction(nameof(Queries));
    }
}
