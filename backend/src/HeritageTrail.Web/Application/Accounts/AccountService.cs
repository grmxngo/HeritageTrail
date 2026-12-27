using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Events;
using HeritageTrail.Web.Models;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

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
    /// <param name="memberId">The signed-in member.</param>
    /// <param name="since">Sent by a page that is already open: what is new is counted from the start of its visit.</param>
    public async Task<OperationResult> Index(string memberId, DateTime? since = null)
    {
        // Keep contact details on the private account endpoint only.
        var profile = await _db.Users.Find(u => u.Id == memberId)
            .Project(u => new { u.Id, u.Name, u.Email, u.Occupation, u.Organization, u.Phone, u.Address, u.CreatedAt,
                u.ProfileVersion, emailVerified = !Mql.IsNullOrMissing(u.EmailVerifiedAt), canChangeEmail = u.Role == DomainContracts.MemberRole, hasAvatar = !Mql.IsNullOrMissing(u.AvatarWebP) })
            .FirstOrDefaultAsync();
        // 1. Interests first; they hold the ids of the programmes.
        var interests = await _db.Interests.Find(i => i.UserId == memberId).ToListAsync();
        var eventIds = interests.Select(i => i.EventId).ToList();

        // 2. Load exactly those programmes. "Contains" becomes an $in query; an empty list is skipped so the
        //    database is not asked for an impossible match.
        var events = eventIds.Count == 0
            ? new List<Event>()
            : await _db.Events.Find(e => eventIds.Contains(e.Id)).SortBy(e => e.StartDate).ToListAsync();
        var checkedInEventIds = interests.Where(i => i.CheckedInAt.HasValue).Select(i => i.EventId).ToList();

        // Only a member who registered before the change has to hear about it.
        var changes = events.Select(e => (e.Id, Text: e.ChangesSince(interests.First(i => i.EventId == e.Id).CreatedAt)))
            .Where(e => e.Text is not null).ToDictionary(e => e.Id, e => e.Text);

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

        // The members of a programme see who will meet them. The name is not public.
        var now = DateTime.UtcNow;
        var coming = events.Where(e => e.CoordinatorId is not null && !e.HasEnded(now)).ToList();
        var leaders = coming.Select(e => e.CoordinatorId!).ToList();
        var names = (await _db.Users.Find(u => leaders.Contains(u.Id)).Project(u => new { u.Id, u.Name }).ToListAsync()).ToDictionary(u => u.Id, u => u.Name);
        var coordinators = coming.Where(e => names.ContainsKey(e.CoordinatorId!)).ToDictionary(e => e.Id, e => names[e.CoordinatorId!]);

        // 4. What staff did since the member last looked.
        var account = await _db.Users.Find(u => u.Id == memberId).Project(u => new { u.AccountSeenAt, u.RoleChangedAt, u.Role }).FirstOrDefaultAsync();
        var stored = account?.AccountSeenAt;
        var seenAt = since ?? stored ?? profile?.CreatedAt ?? now;
        var fresh = Fresh(seenAt, events, interests, queries);
        if (stored is null || account?.RoleChangedAt > stored || Fresh(stored.Value, events, interests, queries).Count > 0)
            await _db.Users.UpdateOneAsync(u => u.Id == memberId, Builders<User>.Update.Set(u => u.AccountSeenAt, now));

        return Ok(new { profile, events, checkedInEventIds, changes, coordinators, queries, invitations, seenAt, fresh,
            // A new coordinator reads it on the page with their programmes.
            coordinatorEnded = account?.Role == DomainContracts.MemberRole && account.RoleChangedAt > seenAt });
    }

    private static bool Changed(Event ev, List<EventInterest> interests) =>
        ev.Change is not null && interests.Exists(i => i.EventId == ev.Id && i.CreatedAt < ev.Change.At);

    // Ids of the programmes and queries on which staff acted after that moment.
    private static List<string> Fresh(DateTime seen, List<Event> events, List<EventInterest> interests, List<MemberQuery> queries) =>
        [.. events.Where(e => e.CancelledAt > seen || (e.Change?.At > seen && Changed(e, interests))).Select(e => e.Id),
            .. queries.Where(q => q.RepliedAt > seen).Select(q => q.Id)];

    /// <summary>Whether the account page holds something the member has not seen. The site menu marks it.</summary>
    public async Task<bool> HasNewsAsync(string memberId)
    {
        var user = await _db.Users.Find(u => u.Id == memberId).Project(u => new { u.AccountSeenAt, u.CreatedAt }).FirstOrDefaultAsync();
        if (user is null) return false;
        var seen = user.AccountSeenAt ?? user.CreatedAt;
        if (await _db.Queries.Find(q => q.UserId == memberId && q.RepliedAt > seen).AnyAsync()) return true;
        var interests = await _db.Interests.Find(i => i.UserId == memberId).ToListAsync();
        var ids = interests.Select(i => i.EventId).ToList();
        var events = await _db.Events.Find(e => ids.Contains(e.Id) && (e.CancelledAt > seen || e.Change!.At > seen)).ToListAsync();
        return Fresh(seen, events, interests, []).Count > 0;
    }

    public sealed record ProfileRequest(string Name, string Occupation, string? Organization, string? Phone,
        string? Address, long? ProfileVersion, string ExpectedEmail);

    private static FilterDefinition<User> ProfileMatch(string id, string? stamp, string email, long version)
    {
        var match = Builders<User>.Filter;
        var revision = match.Eq(u => u.ProfileVersion, version);
        // A member created before versioning has no stored field until the first write.
        if (version == 0) revision |= match.Exists(u => u.ProfileVersion, false);
        return match.Where(u => u.Id == id && u.Email == email && u.SessionStamp == stamp) & revision;
    }

    public Task<byte[]?> AvatarAsync(string id) =>
        _db.Users.Find(u => u.Id == id).Project(u => u.AvatarWebP).FirstOrDefaultAsync();

    public async Task<bool> SaveAvatarAsync(string id, string? stamp, string email, long version, byte[]? bytes)
    {
        var update = bytes is null ? Builders<User>.Update.Unset(u => u.AvatarWebP)
            : Builders<User>.Update.Set(u => u.AvatarWebP, bytes);
        var result = await _db.Users.UpdateOneAsync(ProfileMatch(id, stamp, email, version),
            update.Inc(u => u.ProfileVersion, 1));
        return result.ModifiedCount == 1;
    }

    public Task<User?> UpdateProfileAsync(string id, string? stamp, ProfileRequest body)
    {
        var match = ProfileMatch(id, stamp, body.ExpectedEmail, body.ProfileVersion!.Value);
        var update = Builders<User>.Update.Set(u => u.Name, body.Name.Trim())
            .Set(u => u.Occupation, body.Occupation.Trim())
            .Set(u => u.Organization, body.Organization?.Trim())
            .Set(u => u.Phone, body.Phone?.Trim()).Set(u => u.Address, body.Address?.Trim())
            .Inc(u => u.ProfileVersion, 1);
        return _db.Users.FindOneAndUpdateAsync(match, update,
            new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.After })!;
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
