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
            : (Builders<Event>.Filter.Gte(e => e.StartDate, now) | Builders<Event>.Filter.Gt(e => e.EndDate, now));
        if (!string.IsNullOrWhiteSpace(type))
            filter &= Builders<Event>.Filter.Eq(e => e.Type, type);

        // 3. Read in start order, so the page shows the next programme first.
        var items = await _db.Events.Find(filter).SortBy(e => e.StartDate).ToListAsync();
        await PopulateProgress(_db, items);
        return Ok(new { upcoming = !all, count = items.Count, items });
    }

    internal static async Task PopulateProgress(IHeritageTrailDb db, List<Event> items)
    {
        if (items.Count == 0) return;
        var ids = items.Select(e => e.Id).ToArray();
        var counts = await db.Interests.Aggregate().Match(i => ids.Contains(i.EventId))
            .Group(i => i.EventId, group => new { Id = group.Key, Count = group.Count() })
            .ToListAsync();
        var registered = counts.ToDictionary(c => c.Id, c => c.Count);
        foreach (var item in items)
            item.Progress = item.ProgressFor(registered.GetValueOrDefault(item.Id));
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
        ev.Progress = await Attendance(ev, _db.Interests.Aggregate());
        return Ok(ev);
    }

    // Both totals must describe the same set of registrations. Never project participant identities.
    private static async Task<ProgrammeProgress> Attendance(Event ev, IAggregateFluent<EventInterest> interests)
    {
        var counts = await interests.Match(i => i.EventId == ev.Id)
            .Group(i => i.EventId, group => new
            {
                Registered = group.LongCount(),
                // A new registration omits CheckedInAt. Undoing check-in stores an explicit null.
                Present = group.Sum(i => (i.CheckedInAt ?? DateTime.MinValue) != DateTime.MinValue ? 1L : 0L)
            }).FirstOrDefaultAsync();
        return ev.ProgressFor(counts?.Registered ?? 0, counts?.Present ?? 0);
    }

    // Read the public counts and the caller's own status from the same point in time.
    public Task<OperationResult> GetInterest(string slug, string? memberId) =>
        _db.SnapshotAsync<OperationResult>(async session =>
        {
            var ev = await _db.Events.Find(session, e => e.Slug == slug).FirstOrDefaultAsync();
            if (ev is null) return NotFound(new { error = $"Event '{slug}' not found" });

            var mine = memberId is null ? null : await _db.Interests
                .Find(session, i => i.EventId == ev.Id && i.UserId == memberId).FirstOrDefaultAsync();
            var progress = await Attendance(ev, _db.Interests.Aggregate(session));
            var photos = await _db.Gallery.Find(session, g => g.RefType == "event" && g.RefId == ev.Id)
                .Project(g => new { g.Id, g.Caption, g.ImageUrl, g.Step }).ToListAsync();
            return Ok(new
            {
                interested = mine != null, checkedIn = mine?.CheckedInAt != null,
                progress, photos,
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
            if (ev.RegistrationClosesAt <= _clock.GetUtcNow().UtcDateTime)
                return BadRequest(new { error = "Registration has closed for this programme." });
            if (expectedStart != ev.StartDate || expectedClose != ev.RegistrationClosesAt)
                return BadRequest(new { error = "The programme time changed. Review the new time before continuing." });

            if (attendanceVersion != ev.AttendanceVersion)
                return BadRequest(new { error = "The programme changed. Review the venue, times and itinerary before continuing." });

            var pair = Builders<EventInterest>.Filter.Where(i => i.EventId == ev.Id && i.UserId == memberId);
            if (ev.CurrentStep != 0)
                return BadRequest(new { error = "This programme has already started." });
            if (!interested && await _db.Interests.Find(session, pair & Builders<EventInterest>.Filter.Ne(i => i.CheckedInAt, null)).AnyAsync())
                return BadRequest(new { error = "You have checked in. Ask the coordinator to undo check-in first." });
            if (interested && ev.Capacity is int limit && !await _db.Interests.Find(session, pair).AnyAsync()
                && await _db.Interests.Find(session, i => i.EventId == ev.Id).CountDocumentsAsync() >= limit)
                return BadRequest(new { error = "This programme is full." });
            bool changed;
            if (interested)
            {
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
            // A change to the set of people invalidates a staff decision, even for a same-count swap.
            if (changed)
                await _db.Events.UpdateOneAsync(session, e => e.Id == ev.Id,
                    Builders<Event>.Update.Inc(e => e.Revision, 1));
            var progress = await Attendance(ev, _db.Interests.Aggregate(session));
            return Ok(new { interested, progress });
        });
}
