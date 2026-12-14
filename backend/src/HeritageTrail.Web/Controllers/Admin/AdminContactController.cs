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
        var cleanEmail = (email ?? "").Trim();
        if (string.IsNullOrWhiteSpace(address) || cleanEmail.Length == 0)
        {
            TempData["Error"] = "Address and email are required.";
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
                Address = address.Trim(),
                Phone = (phone ?? "").Trim(),
                Email = cleanEmail,
                Note = (note ?? "").Trim()
            });
        }
        else
        {
            await _db.ContactInfos.UpdateOneAsync(
                c => c.Id == existing.Id,
                Builders<ContactInfo>.Update
                    .Set(c => c.Address, address.Trim())
                    .Set(c => c.Phone, (phone ?? "").Trim())
                    .Set(c => c.Email, cleanEmail)
                    .Set(c => c.Note, (note ?? "").Trim()));
        }

        TempData["Notice"] = "Contact info saved.";
        return RedirectToAction(nameof(Contact));
    }
}
