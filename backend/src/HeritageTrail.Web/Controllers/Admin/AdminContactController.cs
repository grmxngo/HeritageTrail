using HeritageTrail.Web.Application.Abstractions;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models.ViewModels;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

/// <summary>
/// ADMIN → "Contact Us": the office details shown on the public Contact Us page, and the messages visitors
/// sent through its form.
/// </summary>
public sealed class AdminContactController : AdminControllerBase
{
    private readonly IHeritageTrailDb _db;

    public AdminContactController(IHeritageTrailDb db) : base("Contact")
    {
        _db = db;
    }

    /// <summary>GET /admin/contact — the details form and the list of messages, newest first.</summary>
    [HttpGet("/admin/contact")]
    public async Task<IActionResult> Contact()
    {
        return View(new AdminContact
        {
            Info = await _db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync(),
            Messages = await _db.ContactMessages.Find(FilterDefinition<ContactMessage>.Empty)
                .SortByDescending(m => m.CreatedAt).ToListAsync(),
        });
    }

    /// <summary>POST /admin/contact — saves the office details (there is exactly one such document).</summary>
    [HttpPost("/admin/contact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactSave(string? address, string? phone, string? email, string? note)
    {
        // 1. An address and an e-mail address must be given, and the e-mail address must be well formed —
        //    visitors will write to it.
        var cleanAddress = (address ?? "").Trim();
        var cleanPhone = (phone ?? "").Trim();
        var cleanNote = (note ?? "").Trim();
        var cleanEmail = (email ?? "").Trim();
        if (cleanAddress.Length == 0 || cleanEmail.Length == 0)
        {
            TempData["Error"] = "Address and email are required.";
            return RedirectToAction(nameof(Contact));
        }
        if (cleanAddress.Length > 200 || cleanPhone.Length > 40 || cleanNote.Length > 200)
        {
            TempData["Error"] = "Address, phone, or note exceeds the allowed length.";
            return RedirectToAction(nameof(Contact));
        }
        if (!InputRules.IsEmail(cleanEmail))
        {
            TempData["Error"] = "Enter a valid email address.";
            return RedirectToAction(nameof(Contact));
        }

        // 2. Insert the first document, or update the existing one.
        var existing = await _db.ContactInfos.Find(FilterDefinition<ContactInfo>.Empty).FirstOrDefaultAsync();
        if (existing is null)
        {
            await _db.ContactInfos.InsertOneAsync(new ContactInfo
            {
                Address = cleanAddress,
                Phone = cleanPhone,
                Email = cleanEmail,
                Note = cleanNote
            });
        }
        else
        {
            await _db.ContactInfos.UpdateOneAsync(
                c => c.Id == existing.Id,
                Builders<ContactInfo>.Update
                    .Set(c => c.Address, cleanAddress)
                    .Set(c => c.Phone, cleanPhone)
                    .Set(c => c.Email, cleanEmail)
                    .Set(c => c.Note, cleanNote));
        }

        TempData["Notice"] = "Contact info saved.";
        return RedirectToAction(nameof(Contact));
    }

    /// <summary>POST /admin/contact/messages/{id}/delete — removes a visitor message from the inbox.</summary>
    [HttpPost("/admin/contact/messages/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactMessageDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Contact));
        var result = await _db.ContactMessages.DeleteOneAsync(m => m.Id == id);
        if (result.DeletedCount > 0)
            TempData["Notice"] = "Message removed.";
        return RedirectToAction(nameof(Contact));
    }
}
