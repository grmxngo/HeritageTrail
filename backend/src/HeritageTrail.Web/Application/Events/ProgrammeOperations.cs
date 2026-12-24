using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

public sealed class ProgrammeOperations(IHeritageTrailDb db, TimeProvider clock)
{
    private const string Cancelled = "The programme has been cancelled.";

    /// <summary>Length of the reason that members read.</summary>
    public const int MinReason = 5, MaxReason = 300;

    /// <summary>The coordinator's programmes, and those that somebody else has taken over and that are still to come.</summary>
    public async Task<List<AssignedProgramme>> AssignedAsync(string actor)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var programmes = await db.Events.Find(e => e.CoordinatorId == actor ||
                (e.PreviousCoordinatorId == actor && e.CoordinatorId != null && e.FinishedAt == null && e.CancelledAt == null && e.EndDate > now))
            .SortBy(e => e.StartDate).ToListAsync();
        var ids = programmes.Select(e => e.Id).ToList();
        var registered = await db.Interests.Find(i => ids.Contains(i.EventId)).Project(i => new { i.EventId, i.CreatedAt }).ToListAsync();
        var others = programmes.Select(e => e.CoordinatorId).Where(id => id != actor).ToList();
        var names = (await db.Users.Find(u => others.Contains(u.Id)).Project(u => new { u.Id, u.Name }).ToListAsync()).ToDictionary(u => u.Id, u => u.Name);
        return [.. programmes.Select(e => e.CoordinatorId == actor
            ? new AssignedProgramme(e, News(e, registered.Where(i => i.EventId == e.Id).Select(i => i.CreatedAt)), null)
            : new AssignedProgramme(e, null, names.GetValueOrDefault(e.CoordinatorId!)))];
    }

    /// <summary>True once, on the first visit of somebody who has just become a coordinator.</summary>
    public async Task<bool> WelcomeAsync(string actor) => (await db.Users.UpdateOneAsync(
        u => u.Id == actor && u.RoleChangedAt != null, Builders<User>.Update.Unset(u => u.RoleChangedAt))).ModifiedCount == 1;

    /// <summary>Whether the coordinator's list has something they have not seen.</summary>
    public async Task<bool> HasNewsAsync(string actor) => (await AssignedAsync(actor)).Exists(p => p.News is not null);

    // What happened since the coordinator last opened the programme, in a few words.
    private static string? News(Event ev, IEnumerable<DateTime> registered)
    {
        if (ev.Finished) return null;
        if (ev.CoordinatorSeenAt is not { } seen) return "New";
        if (ev.CancelledAt > seen) return "Just cancelled";
        var joined = registered.Count(at => at > seen);
        var left = (ev.Withdrawals ?? []).Count(w => w.At > seen);
        var parts = new[] { ev.Change?.At > seen ? "Time or place changed" : "", joined > 0 ? $"{joined} new" : "", left > 0 ? $"{left} withdrew" : "" };
        return parts.All(p => p.Length == 0) ? null : string.Join(", ", parts.Where(p => p.Length > 0));
    }

    // A coordinator sees only assigned events. No personal contact information is sent to the roster.
    // since: an open page asks again with the moment its visit began, so what is new stays marked until they leave.
    public async Task<ProgrammeDesk?> DeskAsync(string id, string actor, bool admin, DateTime? since = null)
    {
        var desk = await ReadAsync(id, actor, admin, since);
        if (desk is null || admin) return desk;
        var ev = desk.Programme;
        // Written only when there is something new, so that an open page does not keep writing.
        if (ev.CoordinatorId == actor && (ev.CoordinatorSeenAt is null || await db.Interests.Find(i => i.EventId == id && i.CreatedAt > ev.CoordinatorSeenAt).AnyAsync()
            || ev.Change?.At > ev.CoordinatorSeenAt || ev.CancelledAt > ev.CoordinatorSeenAt || ev.Withdrawals?.Exists(w => w.At > ev.CoordinatorSeenAt) == true))
            await db.Events.UpdateOneAsync(e => e.Id == id && e.CoordinatorId == actor,
                Builders<Event>.Update.Set(e => e.CoordinatorSeenAt, desk.Now));
        return desk;
    }

    /// <summary>A coordinator who opens a programme that somebody else now leads is told so.</summary>
    public Task<bool> TakenOverAsync(string id, string actor) =>
        db.Events.Find(e => e.Id == id && e.PreviousCoordinatorId == actor).AnyAsync();

    private Task<ProgrammeDesk?> ReadAsync(string id, string actor, bool admin, DateTime? since) =>
        db.SnapshotAsync<ProgrammeDesk?>(async session =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null || (!admin && ev.CoordinatorId != actor)) return null;
            var members = await db.Interests.Find(session, i => i.EventId == id).SortBy(i => i.CreatedAt).ToListAsync();
            var withdrawn = ev.Withdrawals ?? [];
            var seen = admin ? null : since ?? ev.CoordinatorSeenAt;
            var ids = members.Select(i => i.UserId).Concat(withdrawn.Select(w => w.UserId)).ToArray();
            var names = await db.Users.Find(session, u => ids.Contains(u.Id))
                .Project(u => new { u.Id, u.Name, Locked = u.LockedAt != null }).ToListAsync();
            var byId = names.ToDictionary(u => u.Id);
            var roster = members.Select(i => new AttendanceRow(i.Id, byId.GetValueOrDefault(i.UserId)?.Name ?? "Unknown member",
                i.CheckedInAt.HasValue, byId.GetValueOrDefault(i.UserId)?.Locked == true, i.CreatedAt > seen)).ToList();
            var coordinators = admin ? await db.Users.Find(session, u => u.Role == DomainContracts.CoordinatorRole && u.LockedAt == null)
                .SortBy(u => u.Name).Project(u => new CoordinatorOption(u.Id, u.Name, u.Email)).ToListAsync() : [];
            return new ProgrammeDesk(ev, roster, coordinators, now,
                [.. withdrawn.Where(w => byId.ContainsKey(w.UserId)).OrderByDescending(w => w.At).Select(w => new WithdrawnRow(byId[w.UserId].Name, w.At, w.At > seen))], seen);
        });

    /// <summary>Puts one coordinator in charge of a programme that is not finished.</summary>
    public Task<EditResult> AssignAsync(string id, string coordinator) =>
        db.CatalogueWriteAsync(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null) return EditResult.Missing;
            if (ev.Finished) return EditResult.Error("The programme is already finished.");
            if (ev.Cancelled) return EditResult.Error(Cancelled);
            if (!ObjectId.TryParse(coordinator, out _) ||
                !await db.Users.Find(session, u => u.Id == coordinator && u.Role == DomainContracts.CoordinatorRole && u.LockedAt == null).AnyAsync())
                return EditResult.Error("Choose a current coordinator.");
            if (ev.CoordinatorId != coordinator)
            {
                // Whoever leads the programme is not on its own list of participants.
                await db.Interests.DeleteOneAsync(session, i => i.EventId == id && i.UserId == coordinator);
                await db.Events.UpdateOneAsync(session, e => e.Id == id, Builders<Event>.Update
                    .Set(e => e.CoordinatorId, coordinator).Set(e => e.PreviousCoordinatorId, ev.CoordinatorId)
                    .Unset(e => e.CoordinatorSeenAt).Inc(e => e.Revision, 1));
            }
            return EditResult.Notice("Coordinator saved. They see the programme on their page.");
        });

    /// <summary>
    /// Checks one person in, or takes it back. The page may be out of date: somebody else registering must not
    /// stop the coordinator, so only this registration has to exist. An admin can stand in for an absent coordinator.
    /// </summary>
    public Task<EditResult> CheckAsync(string id, string actor, bool admin, string registration, bool present) =>
        db.CatalogueWriteAsync(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null || (!admin && ev.CoordinatorId != actor)) return EditResult.Missing;
            var now = clock.GetUtcNow().UtcDateTime;
            if (ev.Finished) return EditResult.Error("The programme is finished. Attendance can no longer change.");
            if (ev.Cancelled) return EditResult.Error(Cancelled);
            if (!ev.CanCheckIn(now)) return EditResult.Error("Check-in is not open yet.");
            var person = await db.Interests.Find(session, i => i.Id == registration && i.EventId == id).FirstOrDefaultAsync();
            if (person is null) return EditResult.Error("This person has withdrawn their interest.");
            // Pressing the button twice keeps the first arrival time.
            if (person.CheckedInAt.HasValue != present)
            {
                await db.Interests.UpdateOneAsync(session, i => i.Id == registration,
                    Builders<EventInterest>.Update.Set(i => i.CheckedInAt, present ? now : (DateTime?)null));
                // Attendance locks the programme, so an edit form that is already open must become out of date.
                await db.Events.UpdateOneAsync(session, e => e.Id == id, Builders<Event>.Update.Inc(e => e.Revision, 1));
            }
            return EditResult.Notice(present ? "Checked in." : "Check-in undone.");
        });

    /// <summary>
    /// Finishes a programme that has started. An admin can do it too, so an absent coordinator cannot leave it open.
    /// </summary>
    public Task<EditResult> FinishAsync(string id, string actor, bool admin) =>
        db.CatalogueWriteAsync(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null || (!admin && ev.CoordinatorId != actor)) return EditResult.Missing;
            if (ev.Finished) return EditResult.Error("The programme is already finished.");
            if (ev.Cancelled) return EditResult.Error(Cancelled);
            var now = clock.GetUtcNow().UtcDateTime;
            if (!ev.CanFinish(now)) return EditResult.Error("The programme can be finished once it has started.");
            await db.Events.UpdateOneAsync(session, e => e.Id == id,
                Builders<Event>.Update.Set(e => e.FinishedAt, now).Inc(e => e.Revision, 1));
            return EditResult.Notice("Programme finished.");
        });

    /// <summary>Takes back a finish that was pressed by mistake. Attendance stays as it was and can be corrected.</summary>
    public Task<EditResult> ReopenAsync(string id) =>
        db.CatalogueWriteAsync(async session =>
        {
            var reopened = await db.Events.UpdateOneAsync(session, e => e.Id == id && e.FinishedAt != null,
                Builders<Event>.Update.Unset(e => e.FinishedAt).Inc(e => e.Revision, 1));
            return reopened.MatchedCount == 1 ? EditResult.Notice("Programme reopened. Correct the attendance, then finish it again.")
                : EditResult.Error("The programme is not finished.");
        });

    /// <summary>
    /// Cancels a programme that is not over. Registrations stay, so every member who registered still finds it
    /// in their account, with the reason.
    /// </summary>
    public Task<EditResult> CancelAsync(string id, string? reason) =>
        db.CatalogueWriteAsync(async session =>
        {
            var words = (reason ?? "").Trim().ReplaceLineEndings(" ");
            if (words.Length is < MinReason or > MaxReason)
                return EditResult.Error($"Write a reason of {MinReason} to {MaxReason} characters. Members will read it.");
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null) return EditResult.Missing;
            if (ev.Cancelled) return EditResult.Error(Cancelled);
            var now = clock.GetUtcNow().UtcDateTime;
            if (!ev.CanCancel(now)) return EditResult.Error("The programme is over and can no longer be cancelled.");
            // The attendance version makes an open programme page read the change before anybody registers.
            await db.Events.UpdateOneAsync(session, e => e.Id == id, Builders<Event>.Update
                .Set(e => e.CancelledAt, now).Set(e => e.CancelReason, words)
                .Inc(e => e.Revision, 1).Inc(e => e.AttendanceVersion, 1));
            return EditResult.Notice("Programme cancelled. Members see the reason on its page and in their account.");
        });
}
