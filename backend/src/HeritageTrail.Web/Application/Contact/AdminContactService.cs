using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Contact;

public sealed class AdminContactService(IHeritageTrailDb db)
{
    public async Task<AdminContact> LoadAsync()
    {
        return new AdminContact
        {
            Info = await db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync(),
            Messages = await db.ContactMessages.Find(FilterDefinition<ContactMessage>.Empty)
                .SortByDescending(m => m.CreatedAt).ToListAsync(),
        };
    }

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

    public async Task<EditResult> DeleteMessageAsync(string id)
    {
        var result = await db.ContactMessages.DeleteOneAsync(m => m.Id == id);
        return result.DeletedCount > 0 ? EditResult.Notice("Message removed.") : EditResult.Missing;
    }
}
