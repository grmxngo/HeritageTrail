using HeritageTrail.Web.Application.Contact;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminContactController(AdminContactService service) : AdminControllerBase("Contact")
{
    [HttpGet("/admin/contact")]
    public async Task<IActionResult> Contact() =>
        View(await service.LoadAsync());

    [HttpPost("/admin/contact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactSave(string? address, string? phone, string? email, string? note) =>
        Finish(await service.SaveAsync(address, phone, email, note), nameof(Contact));

    [HttpPost("/admin/contact/messages/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactMessageDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Contact));
        return Finish(await service.DeleteMessageAsync(id), nameof(Contact));
    }
}
