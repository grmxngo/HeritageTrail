using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Sites;

/// <summary>
/// Use cases behind the public site pages: listing and searching heritage sites, reading one site, the
/// programmes at a site, and inviting a friend by mail.
/// </summary>
public sealed class SitesService : ApplicationService
{
    private readonly IHeritageTrailDb _db;
    private readonly IEmailSender _mail;
    private readonly EnvironmentInfo _env;
    private readonly ILogger<SitesService> _logger;

    public SitesService(IHeritageTrailDb db, IEmailSender mail, EnvironmentInfo env, ILogger<SitesService> logger)
    {
        _db = db;
        _mail = mail;
        _env = env;
        _logger = logger;
    }

    /// <summary>Body of the "invite a friend" request: just the friend's e-mail address.</summary>
    public sealed record InviteRequest(string Email);

    /// <summary>
    /// Sends an invitation mail and records it ("USER: can send mail to invite other friends to explore the
    /// heritage site").
    /// </summary>
    /// <param name="slug">Site the friend is invited to.</param>
    /// <param name="body">The friend's address.</param>
    /// <param name="memberId">Id of the signed-in member who invites.</param>
    /// <param name="memberName">Name of that member, used in the mail text.</param>
    public async Task<OperationResult> Invite(string slug, InviteRequest? body, string memberId, string? memberName)
    {
        // 1. The site must exist.
        var site = await _db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });

        // 2. The address must be well formed.
        var friend = body?.Email?.Trim() ?? "";
        if (friend.Length == 0 || !InputRules.IsEmail(friend))
            return BadRequest(new { error = "Enter a valid email address." });

        // 3. Send the mail first and keep the result the sender reports ("saved-to-outbox" or
        //    "accepted-by-mail-server"), so the member's account page can say what really happened to it.
        var link = $"{_env.Config.PublicSiteUrl}/sites/{site.Slug}";
        string delivery;
        try
        {
            delivery = await _mail.SendAsync(
                friend,
                $"{memberName} invites you to explore {site.Name}",
                $"Hello,\n\n{memberName} thought you would like to explore {site.Name}.\n\n" +
                $"{site.Name} — {site.Location}\n" +
                "Read about its history, architecture and cultural background, and the programmes coming up:\n" +
                $"{link}\n\n" +
                $"You are receiving this mail because {memberName} entered your address on HeritageTrail.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to deliver invitation email for site {Slug}", site.Slug);
            await _db.Invitations.InsertOneAsync(new Invitation
            {
                FromUserId = memberId,
                ToEmail = friend,
                SiteId = site.Id,
                Status = DomainContracts.MailFailed
            });
            return Unavailable(new { error = "Could not deliver the invitation email right now. Please try again shortly." });
        }

        // 4. Record the invitation against the member and the site.
        await _db.Invitations.InsertOneAsync(new Invitation
        {
            FromUserId = memberId,
            ToEmail = friend,
            SiteId = site.Id,
            Status = delivery
        });

        return Ok(new { ok = true, delivery });
    }

    /// <summary>
    /// Lists heritage sites with optional filters ("USER: can search and view the details of heritage sites").
    /// </summary>
    /// <param name="category">Only sites of this category name.</param>
    /// <param name="q">Search text matched against the name and the location, case-insensitively.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1–50.</param>
    /// <param name="associated">True for "Other heritage locations" only, false for main sites only, null for both.</param>
    public async Task<OperationResult> List(string? category, string? q, int page = 1, int pageSize = 20, bool? associated = null)
    {
        // 1. Guard the search text before it is used.
        if (q?.Length > InputRules.SearchLength) return BadRequest(new { error = "Search must be 200 characters or fewer." });

        // 2. Build one MongoDB filter by combining the parts that were supplied. "filter &= …" joins the
        //    conditions with AND; an untouched Empty filter matches every document.
        var filter = Builders<HeritageSite>.Filter.Empty;
        if (!string.IsNullOrWhiteSpace(category))
            filter &= Builders<HeritageSite>.Filter.Eq(s => s.Category, category);
        if (associated is not null)
            filter &= Builders<HeritageSite>.Filter.Eq(s => s.IsAssociated, associated.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            // The text is escaped so regex characters are matched literally; "i" makes the match case-insensitive.
            var pattern = new BsonRegularExpression(InputRules.LiteralSearch(q), "i");
            filter &= Builders<HeritageSite>.Filter.Or(
                Builders<HeritageSite>.Filter.Regex(s => s.Name, pattern),
                Builders<HeritageSite>.Filter.Regex(s => s.Location, pattern));
        }

        // 3. Clamp the paging numbers, then read the total count and one page of items in alphabetical order.
        var paging = InputRules.Pagination(page, pageSize);
        page = paging.Page;
        pageSize = paging.Size;
        var total = await _db.Sites.CountDocumentsAsync(filter);
        var items = await _db.Sites.Find(filter)
            .SortBy(s => s.Name)
            .Skip(paging.Skip)
            .Limit(pageSize)
            .ToListAsync();

        return Ok(new { total, page, pageSize, items });
    }

    /// <summary>Returns one site by its slug, for the site detail page.</summary>
    public async Task<OperationResult> Get(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });
        return Ok(site);
    }

    /// <summary>Returns the programmes that take place at one site, soonest first.</summary>
    public async Task<OperationResult> Events(string slug)
    {
        var site = await _db.Sites.Find(s => s.Slug == slug).FirstOrDefaultAsync();
        if (site is null) return NotFound(new { error = $"Site '{slug}' not found" });

        var events = await _db.Events.Find(e => e.SiteId == site.Id)
            .SortBy(e => e.StartDate)
            .ToListAsync();
        return Ok(events);
    }
}
