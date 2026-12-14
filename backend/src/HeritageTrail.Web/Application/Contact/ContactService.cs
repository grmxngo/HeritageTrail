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
    public sealed record ContactRequest(string Name, string Email, string Message);

    /// <summary>Returns the office details; 404 until the admin has saved them once.</summary>
    public async Task<OperationResult> Info()
    {
        var info = await _db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync();
        return info is null ? NotFound(new { error = "Contact info not configured" }) : Ok(info);
    }

    /// <summary>Stores a visitor's message for the admin to read.</summary>
    public async Task<OperationResult> Send(ContactRequest? body)
    {
        // 1. All three fields are required.
        if (body is null ||
            string.IsNullOrWhiteSpace(body.Name) || string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Message))
            return BadRequest(new { error = "Name, email and message are all required." });

        // 2. The address must be well formed (this also rejects line breaks).
        if (!InputRules.IsEmail(body.Email))
            return BadRequest(new { error = "Enter a valid email address." });

        // 3. Length limits.
        if (body.Name.Length > FieldLimits.Max("/contact", "name") ||
            body.Message.Length > FieldLimits.Max("/contact", "message"))
            return BadRequest(new { error = "Name or message is too long." });

        await _db.ContactMessages.InsertOneAsync(new ContactMessage
        {
            Name = body.Name.Trim(),
            Email = body.Email.Trim(),
            Message = body.Message.Trim()
        });
        return Ok(new { ok = true });
    }
}
