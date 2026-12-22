using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Accounts;

/// <summary>
/// Returns a member's activity and accepts new questions.
/// </summary>
public sealed class AccountService : ApplicationService
{
    private readonly IHeritageTrailDb _db;

    public AccountService(IHeritageTrailDb db) => _db = db;

    /// <summary>Body of a "raise a query" request.</summary>
    public sealed record QueryRequest(string Subject, string Message, Guid OperationId);

    /// <summary>
    /// Returns the member's programme interests, their queries (with any replies) and their sent invitations.
    /// </summary>
    public async Task<OperationResult> Index(string memberId)
    {
        // 1. Interests first; they hold the ids of the programmes.
        var interests = await _db.Interests.Find(i => i.UserId == memberId).ToListAsync();
        var eventIds = interests.Select(i => i.EventId).ToList();

        // 2. Load exactly those programmes. "Contains" becomes an $in query; an empty list is skipped so the
        //    database is not asked for an impossible match.
        var events = eventIds.Count == 0
            ? new List<Event>()
            : await _db.Events.Find(e => eventIds.Contains(e.Id)).SortBy(e => e.StartDate).ToListAsync();

        // 3. Queries and invitations, newest first; resolve site names so invitations show human-readable places.
        var queries = await _db.Queries.Find(q => q.UserId == memberId).SortByDescending(q => q.CreatedAt).ToListAsync();
        var rawInvitations = await _db.Invitations.Find(i => i.FromUserId == memberId).SortByDescending(i => i.SentAt).ToListAsync();
        var inviteSiteIds = rawInvitations.Select(i => i.SiteId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var inviteSites = inviteSiteIds.Count == 0
            ? new Dictionary<string, HeritageSite>()
            : (await _db.Sites.Find(s => inviteSiteIds.Contains(s.Id)).ToListAsync()).ToDictionary(s => s.Id);

        var invitations = rawInvitations.Select(i =>
        {
            inviteSites.TryGetValue(i.SiteId, out var site);
            return new
            {
                i.Id,
                i.FromUserId,
                i.ToEmail,
                i.SiteId,
                siteName = site?.Name,
                siteSlug = site?.Slug,
                i.SentAt,
                i.Status
            };
        }).ToList();

        return Ok(new { events, queries, invitations });
    }

    /// <summary>Stores a new query from a signed-in member; the admin answers it from the admin console.</summary>
    public async Task<OperationResult> CreateQuery(QueryRequest? body, string memberId)
    {
        // 1. Both fields are required.
        if (body is null || string.IsNullOrWhiteSpace(body.Subject) || string.IsNullOrWhiteSpace(body.Message))
            return BadRequest(new { error = "Subject and message are both required." });

        // 2. Length limits keep a single query reasonable.
        if (body.Subject.Length > FieldLimits.Max("/account", "subject") ||
            body.Message.Length > FieldLimits.Max("/account", "message"))
            return BadRequest(new { error = "Subject or message is too long." });

        // 3. The status starts as "Open"; the member id comes from the sign-in cookie, never from the request.
        if (body.OperationId == Guid.Empty) return BadRequest(new { error = "Reload the form before sending." });
        var entry = new MemberQuery
        {
            OperationId = body.OperationId.ToString("N"),
            UserId = memberId,
            Subject = body.Subject.Trim(),
            Message = body.Message.Trim()
        };
        // The unique index chooses one winner even when both requests arrive together.
        try
        {
            await _db.Queries.WithWriteConcern(WriteConcern.WMajority.With(journal: true)).InsertOneAsync(entry);
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            var existing = await _db.Queries.Find(x => x.OperationId == entry.OperationId).FirstOrDefaultAsync();
            if (existing is null) throw;
            if (existing.UserId != entry.UserId ||
                existing.Subject != entry.Subject ||
                existing.Message != entry.Message)
                return new OperationResult(Outcome.Conflict, new { error = "Submission changed. Review before sending again." });
        }
        return Ok(new { ok = true });
    }
}
