using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

/// <summary>
/// Use cases behind the Events pages: listing programmes, reading one, and registering or withdrawing interest
/// ("USER: can send the interest to take part in the upcoming programmes or heritage events").
/// </summary>
public sealed class EventsService : ApplicationService
{
    private readonly IHeritageTrailDb _db;

    public EventsService(IHeritageTrailDb db) => _db = db;

    /// <summary>
    /// Lists programmes in start order.
    /// </summary>
    /// <param name="all">True for every programme; false (the default) for upcoming ones only.</param>
    /// <param name="type">One of the four programme kinds, or null for all kinds.</param>
    public async Task<OperationResult> List(bool all = false, string? type = null)
    {
        // 1. An unknown kind is a client mistake, not an empty list.
        if (!string.IsNullOrWhiteSpace(type) && !ProgrammeTypes.IsValid(type))
            return BadRequest(new { error = "Unknown programme type." });

        // 2. Build the filter: all programmes, or active ones (upcoming or still in progress).
        var now = DateTime.UtcNow;
        var filter = all
            ? Builders<Event>.Filter.Empty
            : (Builders<Event>.Filter.Gte(e => e.StartDate, now) | Builders<Event>.Filter.Gt(e => e.EndDate, now));
        if (!string.IsNullOrWhiteSpace(type))
            filter &= Builders<Event>.Filter.Eq(e => e.Type, type);

        // 3. Read in start order, so the page shows the next programme first.
        var items = await _db.Events.Find(filter).SortBy(e => e.StartDate).ToListAsync();
        return Ok(new { upcoming = !all, count = items.Count, items });
    }

    /// <summary>Returns one programme by its slug, for the programme detail page.</summary>
    public async Task<OperationResult> Get(string slug)
    {
        var ev = await _db.Events.Find(e => e.Slug == slug).FirstOrDefaultAsync();
        if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });
        if (ObjectId.TryParse(ev.SiteId, out _))
        {
            ev.Site = await _db.Sites.Find(s => s.Id == ev.SiteId)
                .Project(s => new SiteSummary(s.Name, s.Slug, s.Location))
                .FirstOrDefaultAsync();
        }
        return Ok(ev);
    }

    /// <summary>
    /// Tells whether a member already registered interest. A visitor who is not signed in gets a plain "no",
    /// so the page can show the button without a failed request.
    /// </summary>
    public async Task<OperationResult> GetInterest(string slug, string? memberId)
    {
        var ev = await _db.Events.Find(e => e.Slug == slug).FirstOrDefaultAsync();
        if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });

        var interested = memberId is not null &&
            await _db.Interests.CountDocumentsAsync(i => i.EventId == ev.Id && i.UserId == memberId) > 0;
        return Ok(new { interested });
    }

    /// <summary>
    /// Switches the signed-in member's interest for one programme: the first request registers it, the next
    /// withdraws it. Interest is only possible for programmes that have not taken place yet.
    /// </summary>
    public async Task<OperationResult> ToggleInterest(string slug, string memberId)
    {
        // 1. The programme must exist and still be ahead of us.
        var ev = await _db.Events.Find(e => e.Slug == slug).FirstOrDefaultAsync();
        if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });
        if (ev.StartDate <= DateTime.UtcNow)
            return BadRequest(new { error = "This programme has already taken place." });

        // 2. Look for an existing record for this member and programme.
        var existing = await _db.Interests.Find(i => i.EventId == ev.Id && i.UserId == memberId).FirstOrDefaultAsync();
        if (existing is null)
        {
            // 3a. None yet: create it. The unique index on (EventId, UserId) is the backstop for two requests
            //     arriving at the same moment; the second one fails with a duplicate key, which is the outcome
            //     we wanted anyway, so it is accepted.
            try
            {
                await _db.Interests.InsertOneAsync(new EventInterest { EventId = ev.Id, UserId = memberId });
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                // A concurrent request already created the record.
            }
            return Ok(new { interested = true });
        }

        // 3b. It exists: remove it (withdraw).
        await _db.Interests.DeleteOneAsync(i => i.Id == existing.Id);
        return Ok(new { interested = false });
    }
}
