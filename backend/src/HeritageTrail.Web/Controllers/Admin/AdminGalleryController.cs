using HeritageTrail.Web.Application.Media;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers.Admin;

public sealed class AdminGalleryController(AdminGalleryService service) : AdminControllerBase("Gallery")
{
    [HttpGet("/admin/gallery")]
    public async Task<IActionResult> Gallery() =>
        View(await service.ListAsync());

    [HttpPost("/admin/gallery")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryAdd(string? caption, string? imageUrl, string? refType, string? refTarget, IFormFile? photo) =>
        Finish(await service.AddAsync(caption, imageUrl, refType, refTarget, photo), nameof(Gallery));

    [HttpPost("/admin/gallery/{id}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GalleryDelete(string id)
    {
        if (!IsValidId(id)) return RedirectToAction(nameof(Gallery));
        return Finish(await service.DeleteAsync(id), nameof(Gallery));
    }
}
