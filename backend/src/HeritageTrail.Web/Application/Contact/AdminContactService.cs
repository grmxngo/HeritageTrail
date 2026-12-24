using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Contact;

public sealed class AdminContactService(IHeritageTrailDb db)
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

    /// <summary>Marks a message as handled, or as waiting again.</summary>
    public async Task<EditResult> HandleMessageAsync(string id, bool handled)
    {
        // Pressing the button twice keeps the first time.
        var result = await db.ContactMessages.UpdateOneAsync(m => m.Id == id && (m.HandledAt != null) != handled,
            Builders<ContactMessage>.Update.Set(m => m.HandledAt, handled ? DateTime.UtcNow : (DateTime?)null));
        if (result.MatchedCount == 0 && !await db.ContactMessages.Find(m => m.Id == id).AnyAsync()) return EditResult.Missing;
        return EditResult.Notice(handled ? "Message marked as handled." : "Message is waiting again.");
    }

    /// <summary>Deletes one visitor message.</summary>
    public async Task<EditResult> DeleteMessageAsync(string id)
    {
        var result = await db.ContactMessages.DeleteOneAsync(m => m.Id == id);
        return result.DeletedCount > 0 ? EditResult.Notice("Message removed.") : EditResult.Missing;
    }
}
