using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

/// <summary>
/// Lists programmes and applies member interest changes against the published schedule.
/// </summary>
public sealed class EventsService : ApplicationService
{
    private readonly IHeritageTrailDb _db;

    private readonly TimeProvider _clock;
    public EventsService(IHeritageTrailDb db, TimeProvider clock) => (_db, _clock) = (db, clock);

    /// <summary>
    /// Lists programmes in start order.
    /// </summary>
    /// <param name="all">True for every programme; false (the default) for upcoming ones only.</param>
    /// <param name="type">One of the four programme kinds, or null for all kinds.</param>
    public async Task<OperationResult> List(bool all = false, string? type = null)
    {
        // 1. An unknown kind is a client mistake, not an empty list.
        if (!string.IsNullOrWhiteSpace(type) && !EventTypes.IsValid(type))
            return BadRequest(new { error = "Unknown programme type." });

        // 2. Build the filter: all programmes, or active ones (upcoming or still in progress).
        var now = _clock.GetUtcNow().UtcDateTime;
        var filter = all
            ? Builders<Event>.Filter.Empty
            : (Builders<Event>.Filter.Gte(e => e.StartDate, now) | Builders<Event>.Filter.Gt(e => e.EndDate, now))
                & Builders<Event>.Filter.Eq(e => e.FinishedAt, null) & Builders<Event>.Filter.Eq(e => e.CancelledAt, null);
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
                .Project(s => new SiteSummary(s.Name, s.Slug, s.Location, s.Images))
                .FirstOrDefaultAsync();
        }
        return Ok(ev);
    }

    /// <summary>The caller's own status. How many people registered or came is not public.</summary>
    public Task<OperationResult> GetInterest(string slug, string? memberId, bool admin = false) =>
        _db.SnapshotAsync<OperationResult>(async session =>
        {
            var ev = await _db.Events.Find(session, e => e.Slug == slug).FirstOrDefaultAsync();
            if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });

            var mine = memberId is null ? null : await _db.Interests
                .Find(session, i => i.EventId == ev.Id && i.UserId == memberId).FirstOrDefaultAsync();
            // Only the people who take part learn who will meet them.
            var coordinator = mine is null || ev.CoordinatorId is null ? null
                : await _db.Users.Find(session, u => u.Id == ev.CoordinatorId).Project(u => u.Name).FirstOrDefaultAsync();
            return Ok(new
            {
                interested = mine != null, coordinator,
                remaining = Math.Max(0, ev.Capacity - await _db.Interests.CountDocumentsAsync(session, i => i.EventId == ev.Id)),
                // People who run the programme do not register for it.
                staff = admin || (memberId is not null && ev.CoordinatorId == memberId), checkedIn = mine?.CheckedInAt != null,
                ev.Finished,
                ev.StartDate, ev.RegistrationClosesAt, ev.AttendanceVersion,
                registrationClosed = ev.RegistrationClosesAt <= _clock.GetUtcNow().UtcDateTime
            });
        });

    /// <summary>Set the requested state without reversing a previous request from another tab.</summary>
    public Task<OperationResult> SetInterest(string slug, string memberId, bool interested, DateTime expectedStart, DateTime expectedClose, long attendanceVersion) =>
        _db.CatalogueWriteAsync(async session =>
        {
            // Use the stored date for eligibility. If staff moved the walk, ask the visitor to review it.
            var ev = await _db.Events.Find(session, e => e.Slug == slug).FirstOrDefaultAsync();
            if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });
            if (interested && ev.CoordinatorId == memberId) return BadRequest(new { error = "You coordinate this programme, so you do not need to register." });
            if (ev.Cancelled) return BadRequest(new { error = "This programme has been cancelled." });
            if (ev.RegistrationClosesAt <= _clock.GetUtcNow().UtcDateTime)
                return BadRequest(new { error = "Registration has closed for this programme." });
            if (expectedStart != ev.StartDate || expectedClose != ev.RegistrationClosesAt)
                return BadRequest(new { error = "The programme time changed. Review the new time before continuing." });

            if (attendanceVersion != ev.AttendanceVersion)
                return BadRequest(new { error = "The programme changed. Review the venue, times and itinerary before continuing." });

            var pair = Builders<EventInterest>.Filter.Where(i => i.EventId == ev.Id && i.UserId == memberId);
            if (!interested && await _db.Interests.Find(session, pair & Builders<EventInterest>.Filter.Ne(i => i.CheckedInAt, null)).AnyAsync())
                return BadRequest(new { error = "You have checked in. Ask the coordinator to undo check-in first." });
            bool changed;
            if (interested)
            {
                if (!await _db.Interests.Find(session, pair).AnyAsync() &&
                    await _db.Interests.CountDocumentsAsync(session, i => i.EventId == ev.Id) >= ev.Capacity)
                    return BadRequest(new { error = "Fully booked. No place was reserved. Check again later." });
                // Only a new registration gets a timestamp. The unique pair index covers concurrent inserts.
                var inserted = await _db.Interests.UpdateOneAsync(session, pair,
                    Builders<EventInterest>.Update.SetOnInsert(i => i.CreatedAt, _clock.GetUtcNow().UtcDateTime),
                    new UpdateOptions { IsUpsert = true });
                changed = inserted.UpsertedId is not null;
            }
            else
            {
                // Withdrawal is complete even if the row was already removed.
                changed = (await _db.Interests.DeleteOneAsync(session, pair)).DeletedCount != 0;
            }
            // A change to the set of people invalidates a deletion under review, even for a same-count swap.
            if (changed)
            {
                var left = (ev.Withdrawals ?? []).Where(w => w.UserId != memberId);
                if (!interested) left = left.Append(new Withdrawal(memberId, _clock.GetUtcNow().UtcDateTime));
                await _db.Events.UpdateOneAsync(session, e => e.Id == ev.Id,
                    Builders<Event>.Update.Set(e => e.Withdrawals, left.ToList()).Inc(e => e.Activity, 1));
            }
            return Ok(new { interested, remaining = Math.Max(0, ev.Capacity - await _db.Interests.CountDocumentsAsync(session, i => i.EventId == ev.Id)) });
        });
}
