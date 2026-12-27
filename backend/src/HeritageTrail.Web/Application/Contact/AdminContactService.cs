using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Contact;

public sealed class AdminContactService(IHeritageTrailDb db, ILogger<AdminContactService>? log = null)
{
    /// <summary>Loads the office details and the visitor messages: the longest waiting first, then the handled ones, latest first.</summary>
    public async Task<AdminContact> LoadAsync()
    {
        var messages = await db.ContactMessages.Find(FilterDefinition<ContactMessage>.Empty).SortBy(m => m.CreatedAt).ToListAsync();
        return new AdminContact
        {
            Info = await db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync(),
            Messages = [.. messages.Where(m => m.HandledAt is null),
                .. messages.Where(m => m.HandledAt is not null).OrderByDescending(m => m.HandledAt)],
        };
    }

    /// <summary>Checks and saves the office details shown on the Contact Us page.</summary>
    public async Task<EditResult> SaveAsync(string? address, string? phone, string? email, string? note, long? revision)
    {
        var cleanAddress = (address ?? "").Trim();
        var cleanPhone = (phone ?? "").Trim();
        var cleanNote = (note ?? "").Trim();
        var cleanEmail = (email ?? "").Trim();
        if (cleanAddress.Length == 0 || cleanEmail.Length == 0)
            return EditResult.Error("Address and email are required.");
        if (cleanAddress.Length > 200 || cleanPhone.Length > 40 || cleanNote.Length > 200)
            return EditResult.Error("Address, phone, or note exceeds the allowed length.");
        if (cleanPhone.Length > 0 && cleanPhone.Count(char.IsAsciiDigit) < 5)
            return EditResult.Error("Enter a valid phone number, or leave it empty.");
        if (!InputRules.IsEmail(cleanEmail))
            return EditResult.Error("Enter a valid email address.");

        var update = Builders<ContactInfo>.Update
            .Inc(c => c.Revision, 1)
            .Set(c => c.Address, cleanAddress)
            .Set(c => c.Phone, cleanPhone)
            .Set(c => c.Email, cleanEmail)
            .Set(c => c.Note, cleanNote);
        // A version mismatch must never upsert a second office. Only an empty installation may insert.
        var saved = await db.ContactInfos.UpdateOneAsync(EditRevision.Matches<ContactInfo>(revision), update);
        if (saved.MatchedCount == 0)
        {
            if (revision != 0 || await db.ContactInfos.Find(_ => true).AnyAsync()) return EditResult.Conflict;
            try
            {
                // A fixed first ID makes two simultaneous initial saves compete for the same document.
                await db.ContactInfos.InsertOneAsync(new ContactInfo
                {
                    Id = "000000000000000000000001", Revision = 1,
                    Address = cleanAddress, Phone = cleanPhone, Email = cleanEmail, Note = cleanNote
                });
            }
            catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
            {
                return EditResult.Conflict;
            }
        }
        return EditResult.Notice("Contact info saved.");
    }

    public async Task<ContactMessage?> FindMessageAsync(string id) =>
        await db.ContactMessages.Find(m => m.Id == id).FirstOrDefaultAsync();

    public async Task<EditResult> ReplyAsync(string id, string? text, long revision, IEmailSender sender, bool draftOnly = false)
    {
        var answer = text?.Trim() ?? "";
        if (answer.Length == 0 || answer.Length > InputRules.MaxReplyLength)
            return EditResult.Error($"Enter a reply of up to {InputRules.MaxReplyLength} characters.");
        // Claim before SMTP. Do not replay an ambiguous delivery after a timeout or restart.
        var claim = Guid.NewGuid().ToString("N");
        var filter = Builders<ContactMessage>.Filter;
        var version = filter.Eq(x => x.ReplyRevision, revision);
        if (revision == 0) version |= filter.Exists(x => x.ReplyRevision, false);
        var available = version & filter.Where(m => m.Id == id && m.HandledAt == null && m.ReplyClaim == null);
        if (draftOnly || !sender.Configured)
        {
            var saved = await db.ContactMessages.UpdateOneAsync(available,
                Builders<ContactMessage>.Update.Set(m => m.Reply, answer).Set(m => m.ReplyState, "retry")
                    .Inc(m => m.ReplyRevision, 1));
            return saved.ModifiedCount == 0 ? EditResult.Conflict : EditResult.Notice("Draft saved. No email was sent.");
        }
        var message = await db.ContactMessages.FindOneAndUpdateAsync(available,
            Builders<ContactMessage>.Update.Set(m => m.ReplyClaim, claim).Set(m => m.ReplyStartedAt, DateTime.UtcNow)
                .Set(m => m.Reply, answer).Set(m => m.ReplyState, "pending").Inc(m => m.ReplyRevision, 1));
        if (message is null) return EditResult.Conflict;
        var state = "unknown";
        try
        {
            var receipt = await sender.SendAsync(message.Email, "HeritageTrail — Reply to your message",
                $"Hello {message.Name},\n\n{answer}\n\nHeritageTrail");
            if (receipt == DomainContracts.MailAccepted) state = "accepted";
        }
        catch (DeliveryRejectedException) { state = "failed"; }
        catch (Exception ex) { log?.LogWarning("Contact reply {Id} delivery uncertain ({Type})", id, ex.GetType().Name); }
        var update = Builders<ContactMessage>.Update.Set(m => m.ReplyState, state);
        if (state != "unknown") update = update.Unset(m => m.ReplyClaim);
        if (state == "accepted") update = update.Set(m => m.HandledAt, DateTime.UtcNow);
        await db.ContactMessages.UpdateOneAsync(m => m.Id == id && m.ReplyClaim == claim, update);
        return state switch
        {
            "accepted" => EditResult.Notice("Mail server accepted the reply. Marked as handled. Inbox delivery is not confirmed."),
            "failed" => EditResult.Error("The mail server rejected your reply. The draft is saved. Check the address and retry."),
            _ => EditResult.Error("Delivery is uncertain. Check the sender’s Sent folder before deciding whether to resend.")
        };
    }

    public async Task<EditResult> ResolveAsync(string id, long revision, bool delivered)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-2);
        var result = await db.ContactMessages.UpdateOneAsync(m => m.Id == id && m.ReplyRevision == revision &&
            m.ReplyClaim != null && (m.ReplyState == "unknown" || m.ReplyStartedAt <= cutoff),
            Builders<ContactMessage>.Update.Unset(m => m.ReplyClaim).Inc(m => m.ReplyRevision, 1)
                .Set(m => m.ReplyState, delivered ? "checked" : "retry")
                .Set(m => m.HandledAt, delivered ? DateTime.UtcNow : (DateTime?)null));
        if (result.ModifiedCount == 0) return EditResult.Conflict;
        return EditResult.Notice(delivered ? "Marked as sent after manual review." : "Draft unlocked. No email was sent by this action.");
    }

    /// <summary>Marks a message as handled, or as waiting again.</summary>
    public async Task<EditResult> HandleMessageAsync(string id, bool handled)
    {
        // Pressing the button twice keeps the first time.
        var result = await db.ContactMessages.UpdateOneAsync(m => m.Id == id && (m.HandledAt != null) != handled &&
            m.ReplyClaim == null,
            Builders<ContactMessage>.Update.Set(m => m.HandledAt, handled ? DateTime.UtcNow : (DateTime?)null)
                .Inc(m => m.ReplyRevision, 1).Unset(m => m.ReplyClaim));
        if (result.MatchedCount == 0)
        {
            var existing = await FindMessageAsync(id);
            if (existing == null) return EditResult.Error("Message no longer exists.");
            if ((existing.HandledAt != null) != handled) return EditResult.Error("Delivery is in progress. Check again shortly.");
        }
        return EditResult.Notice(handled ? "Message marked as handled." : "Message is waiting again.");
    }

    /// <summary>Deletes one visitor message.</summary>
    public async Task<EditResult> DeleteMessageAsync(string id)
    {
        var result = await db.ContactMessages.DeleteOneAsync(m => m.Id == id && m.ReplyClaim == null);
        return result.DeletedCount > 0 ? EditResult.Notice("Message removed.") : EditResult.Error("Message missing or delivery unresolved. Check your sent mail before deleting.");
    }
}
