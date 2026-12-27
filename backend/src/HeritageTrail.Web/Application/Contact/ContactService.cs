using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Contact;

/// <summary>
/// Use cases behind the "Contact Us" page: reading the office details and sending a message through the form.
/// </summary>
public sealed class ContactService : ApplicationService
{
    private readonly IHeritageTrailDb _db;

    public ContactService(IHeritageTrailDb db) => _db = db;

    /// <summary>Body of a contact-form message.</summary>
    public sealed record ContactRequest(string Name, string Email, string Message, Guid OperationId);

    /// <summary>Returns the office details; 404 until the admin has saved them once.</summary>
    public async Task<OperationResult> Info(bool mailConfigured)
    {
        var info = await _db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync();
        return info is null ? NotFound(new { error = "Contact info not configured" }) : Ok(new { info.Id, info.Address, info.Phone, info.Email, info.Note, mailConfigured });
    }

    /// <summary>Stores a visitor's message for the admin to read.</summary>
    public async Task<OperationResult> Send(ContactRequest? body)
    {
        // 1. All three fields are required.
        if (body is null ||
            InputRules.IsBlank(body.Name) || string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Message))
            return BadRequest(new { error = "Name, email and message are all required." });

        // 2. The address must be well formed (this also rejects line breaks).
        if (!InputRules.IsEmail(body.Email))
            return BadRequest(new { error = "Enter a valid email address." });

        // 3. Length limits.
        if (body.Name.Length > FieldLimits.Max("/contact", "name") ||
            body.Message.Length > FieldLimits.Max("/contact", "message"))
            return BadRequest(new { error = "Name or message is too long." });

        if (body.OperationId == Guid.Empty) return BadRequest(new { error = "Reload the form before sending." });
        var entry = new ContactMessage
        {
            OperationId = body.OperationId.ToString("N"),
            Name = body.Name.Trim(),
            Email = body.Email.Trim(),
            Message = body.Message.Trim()
        };
        // The unique index chooses one winner even when both requests arrive together.
        try
        {
            await _db.ContactMessages.WithWriteConcern(WriteConcern.WMajority.With(journal: true)).InsertOneAsync(entry);
        }
        catch (MongoException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            var existing = await _db.ContactMessages.Find(x => x.OperationId == entry.OperationId).FirstOrDefaultAsync();
            if (existing is null) throw;
            if (existing.Name != entry.Name ||
                existing.Email != entry.Email ||
                existing.Message != entry.Message)
                return new OperationResult(Outcome.Conflict, new { error = "Submission changed. Review before sending again." });
        }
        return Ok(new { ok = true });
    }
}
