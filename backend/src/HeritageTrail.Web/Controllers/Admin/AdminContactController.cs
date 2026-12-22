using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminContactController(AdminContactService service) : AdminControllerBase("Contact")
{
    [HttpGet("/admin/contact")]
    public async Task<IActionResult> Contact() =>
        View(await service.LoadAsync());

    [HttpPost("/admin/contact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactSave([FromForm] string? address, [FromForm] string? phone,
        [FromForm] string? email, [FromForm] string? note,
        [FromForm] long? revision)
    {
        if (CompleteForm("", nameof(address), nameof(phone), nameof(email), nameof(note)))
        {
            var result = await service.SaveAsync(address, phone, email, note, revision);
            if (result.Outcome == Outcome.Success) return Finish(result, nameof(Contact));
            if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
            ModelState.AddModelError("", result.Message);
        }
        // Keep the attempted details available for correction or copying after a conflict.
        var current = await service.LoadAsync();
        return View("Contact", new AdminContact
        {
            Messages = current.Messages,
            Info = new ContactInfo
            {
                Revision = revision ?? -1, Address = address ?? "", Email = email ?? "",
                Note = note ?? "", Phone = phone ?? ""
            }
        });
    }

    [HttpPost("/admin/contact/messages/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactMessageDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Contact));
        return Finish(await service.DeleteMessageAsync(id), nameof(Contact));
    }
}
