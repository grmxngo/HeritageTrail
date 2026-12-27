using HeritageTrail.Web.Application.Contact;
using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Models;
using HeritageTrail.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminContactController(AdminContactService service) : AdminControllerBase("Contact")
{
    /// <summary>Lists the visitor messages.</summary>
    [HttpGet("/admin/contact")]
    public async Task<IActionResult> Contact() =>
        View(await service.LoadAsync());

    /// <summary>Shows the form with the office details.</summary>
    [HttpGet("/admin/contact/details")]
    public async Task<IActionResult> ContactDetails() =>
        View(await service.LoadAsync());

    /// <summary>Saves the office details.</summary>
    [HttpPost("/admin/contact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactSave([FromForm] string? address, [FromForm] string? phone,
        [FromForm] string? email, [FromForm] string? note,
        [FromForm] long? revision)
    {
        if (CompleteForm("", nameof(address), nameof(phone), nameof(email), nameof(note)))
        {
            var result = await service.SaveAsync(address, phone, email, note, revision);
            if (result.Outcome == Outcome.Success) return Finish(result, nameof(ContactDetails));
            if (result.Outcome == Outcome.Conflict) Response.StatusCode = StatusCodes.Status409Conflict;
            ModelState.AddModelError("", result.Message);
        }
        // Keep the attempted details available for correction or copying after a conflict.
        var current = await service.LoadAsync();
        return View("ContactDetails", new AdminContact
        {
            Messages = current.Messages,
            Info = new ContactInfo
            {
                Revision = revision ?? -1, Address = address ?? "", Email = email ?? "",
                Note = note ?? "", Phone = phone ?? ""
            }
        });
    }

    [HttpGet("/admin/contact/messages/{id}/reply")]
    public async Task<IActionResult> Reply(string id)
    {
        var message = IsValidId(id) ? await service.FindMessageAsync(id) : null;
        return message is null ? NotFound() : View(message);
    }

    [HttpPost("/admin/contact/messages/{id}/reply")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendReply(string id, [FromForm] string? reply, [FromForm] long? revision,
        [FromServices] HeritageTrail.Web.Application.Abstractions.IEmailSender sender, [FromForm] bool draftOnly = false)
    {
        if (!IsValidId(id) || revision is null || revision < 0) return BadRequest();
        var result = await service.ReplyAsync(id, reply, revision.Value, sender, draftOnly);
        if (result.Outcome == Outcome.Success) return Finish(result, nameof(Contact));
        var message = await service.FindMessageAsync(id);
        if (message is null) return NotFound();
        if (result.Outcome == Outcome.Conflict) Response.StatusCode = 409;
        ViewData["Draft"] = reply;
        ViewData["Problem"] = result.Message;
        return View("Reply", message);
    }

    [HttpPost("/admin/contact/messages/{id}/resolve")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(string id, [FromForm] long? revision, [FromForm] bool? delivered)
    {
        if (!IsValidId(id) || revision == null || delivered == null) return BadRequest();
        return Finish(await service.ResolveAsync(id, revision.Value, delivered.Value), nameof(Contact));
    }

    /// <summary>Marks one visitor message as handled, or takes that back.</summary>
    [HttpPost("/admin/contact/messages/{id}/handled")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactMessageHandled(string id, [FromForm] bool? handled)
    {
        if (!IsValidId(id) || handled is null) return RedirectToAction(nameof(Contact));
        return Finish(await service.HandleMessageAsync(id, handled.Value), nameof(Contact));
    }

    /// <summary>Deletes one visitor message.</summary>
    [HttpPost("/admin/contact/messages/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactMessageDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Contact));
        return Finish(await service.DeleteMessageAsync(id), nameof(Contact));
    }
}
