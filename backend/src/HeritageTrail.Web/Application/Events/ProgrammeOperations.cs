using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Application.Media;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Events;

public sealed class ProgrammeOperations(IHeritageTrailDb db, TimeProvider clock, ImageUploadService uploads, AssetCleanup cleanup)
{
    public Task<List<Event>> AssignedAsync(string actor) =>
        db.Events.Find(e => e.CoordinatorId == actor).SortBy(e => e.StartDate).ToListAsync();

    // A coordinator sees only assigned events. No personal contact information is sent to the roster.
    public Task<ProgrammeDesk?> DeskAsync(string id, string actor, bool admin) =>
        db.SnapshotAsync<ProgrammeDesk?>(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null || (!admin && ev.CoordinatorId != actor)) return null;
            var members = await db.Interests.Find(session, i => i.EventId == id).SortBy(i => i.CreatedAt).ToListAsync();
            var ids = members.Select(i => i.UserId).ToArray();
            var names = await db.Users.Find(session, u => ids.Contains(u.Id))
                .Project(u => new { u.Id, u.Name }).ToListAsync();
            var byId = names.ToDictionary(u => u.Id, u => u.Name);
            var roster = members.Select(i => new AttendanceRow(i.Id, byId.GetValueOrDefault(i.UserId, "Unknown member"),
                i.CheckedInAt.HasValue)).ToList();
            var coordinators = admin ? await db.Users.Find(session, u => u.Role == DomainContracts.CoordinatorRole)
                .SortBy(u => u.Name).Project(u => new CoordinatorOption(u.Id, u.Name, u.Email)).ToListAsync() : [];
            var photos = await db.ProgrammePhotos.Find(session, p => p.EventId == id).SortBy(p => p.Step)
                .Project(p => new PhotoReview(p.Id, p.Step, p.Caption)).ToListAsync();
            return new ProgrammeDesk(ev, roster, coordinators, photos, clock.GetUtcNow().UtcDateTime);
        });

    public Task<EditResult> AssignAsync(string id, long revision, string coordinator, int minimum, int capacity) =>
        db.CatalogueWriteAsync(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id).FirstOrDefaultAsync();
            if (ev is null) return EditResult.Missing;
            if (ev.Revision != revision || ev.FinishedAt != null) return EditResult.Conflict;
            if (!ObjectId.TryParse(coordinator, out _) ||
                !await db.Users.Find(session, u => u.Id == coordinator && u.Role == DomainContracts.CoordinatorRole).AnyAsync())
                return EditResult.Error("Choose a current coordinator.");
            var count = await db.Interests.Find(session, i => i.EventId == id).CountDocumentsAsync();
            if (minimum < 1 || capacity < minimum || capacity < count)
                return EditResult.Error("Minimum must be positive. Capacity must cover the minimum and all registrations.");
            if (ev.CurrentStep > 0 && (minimum != ev.Minimum || capacity != ev.Capacity))
                return EditResult.Error("Group limits are locked after departure.");
            var update = Builders<Event>.Update.Set(e => e.CoordinatorId, coordinator)
                .Set(e => e.Minimum, minimum).Set(e => e.Capacity, capacity).Inc(e => e.Revision, 1);
            await db.Events.UpdateOneAsync(session, e => e.Id == id, update);
            return EditResult.Notice("Programme assignment saved.");
        });

    // Validate the assignment and revision again inside the same transaction as every staff change.
    private Task<EditResult> ChangeAsync(string id, string actor, long revision,
        Func<IClientSessionHandle, Event, Task<EditResult>> change) =>
        db.CatalogueWriteAsync(async session =>
        {
            var ev = await db.Events.Find(session, e => e.Id == id && e.CoordinatorId == actor).FirstOrDefaultAsync();
            if (ev is null) return EditResult.Missing;
            if (ev.Revision != revision || ev.FinishedAt != null) return EditResult.Conflict;
            var result = await change(session, ev);
            if (result.Outcome == Outcome.Success)
                await db.Events.UpdateOneAsync(session, e => e.Id == id, Builders<Event>.Update.Inc(e => e.Revision, 1));
            return result;
        });

    public Task<EditResult> CheckAsync(string id, string actor, long revision, string registration, bool present) =>
        ChangeAsync(id, actor, revision, async (session, ev) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (!ev.CanCheckIn(now))
                return EditResult.Error("Check-in is closed. Refresh the programme to see the attendance window.");
            var result = await db.Interests.UpdateOneAsync(session, i => i.Id == registration && i.EventId == id,
                Builders<EventInterest>.Update.Set(i => i.CheckedInAt, present ? now : (DateTime?)null));
            return result.MatchedCount == 1
                ? EditResult.Notice(present ? "Checked in." : "Check-in undone.") : EditResult.Missing;
        });

    public Task<EditResult> AdvanceAsync(string id, string actor, long revision) =>
        ChangeAsync(id, actor, revision, async (session, ev) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (ev.CurrentStep == 0)
            {
                var present = await db.Interests.Find(session, i => i.EventId == id && i.CheckedInAt != null).CountDocumentsAsync();
                if (!ev.CanStart(now, present))
                    return EditResult.Error("Check the meeting time, itinerary and minimum attendance before starting.");
            }
            var done = ev.CurrentStep == ev.Itinerary.Count;
            var update = done ? Builders<Event>.Update.Set(e => e.FinishedAt, now)
                : Builders<Event>.Update.Inc(e => e.CurrentStep, 1);
            await db.Events.UpdateOneAsync(session, e => e.Id == id, update);
            return EditResult.Notice(done ? "Programme complete. Photos are ready for review." : "Current stop updated.");
        });

    public async Task<EditResult> SubmitAsync(string id, string actor, long revision, string caption, IFormFile photo)
    {
        if (!await db.Events.Find(e => e.Id == id && e.CoordinatorId == actor).AnyAsync()) return EditResult.Missing;
        if (string.IsNullOrWhiteSpace(caption) || caption.Trim().Length > 160)
            return EditResult.Error("Enter a caption of up to 160 characters.");
        var (image, error) = await AssetRules.PrepareAsync(photo);
        if (image is null) return EditResult.Error(error!);
        return await ChangeAsync(id, actor, revision, async (session, ev) =>
        {
            if (ev.CurrentStep == 0) return EditResult.Error("Start the programme first.");
            await db.ProgrammePhotos.InsertOneAsync(session, new ProgrammePhoto
            {
                EventId = id, SubmittedBy = actor, Step = ev.CurrentStep, Caption = caption.Trim(), WebP = image.Bytes
            });
            return EditResult.Notice("Photo submitted for review.");
        });
    }

    public Task<ProgrammePhoto?> PreviewAsync(string id, string photo) =>
        db.ProgrammePhotos.Find(p => p.EventId == id && p.Id == photo).FirstOrDefaultAsync()!;

    public async Task<EditResult> ReviewAsync(string id, string photo, bool publish)
    {
        var pending = await PreviewAsync(id, photo);
        if (pending is null) return EditResult.Missing;
        if (!await db.Events.Find(e => e.Id == id && e.FinishedAt != null).AnyAsync())
            return EditResult.Error("Finish the programme before reviewing photos.");

        string? url = null;
        if (publish)
        {
            // Only approved bytes reach the public store. A retry always owns a fresh upload key.
            var image = new PreparedImage($"{Guid.NewGuid():N}.webp", pending.WebP);
            var stored = await uploads.SavePreparedAsync(image);
            if (stored.Url is null) return EditResult.Error(stored.Error!);
            url = stored.Url;
        }
        var result = await db.CatalogueWriteAsync(async session =>
        {
            if (!await db.Events.Find(session, e => e.Id == id && e.FinishedAt != null).AnyAsync())
                return EditResult.Missing;
            var removed = await db.ProgrammePhotos.DeleteOneAsync(session, p => p.Id == photo && p.EventId == id);
            if (removed.DeletedCount == 0) return EditResult.Conflict;
            if (url != null)
            {
                await cleanup.PublishAsync(session, url);
                await db.Gallery.InsertOneAsync(session, new GalleryItem
                {
                    RefId = id, RefType = "event", ImageUrl = url, Caption = pending.Caption, Step = pending.Step
                });
            }
            return EditResult.Notice(publish ? "Photo published to Gallery." : "Photo declined and removed.");
        });
        if (result.Outcome != Outcome.Success) await cleanup.DiscardAsync(url);
        return result;
    }
}
