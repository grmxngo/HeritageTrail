using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace HeritageTrail.Web.Controllers.Admin;

[Authorize(Roles = DomainContracts.AdminRole)]
public abstract class AdminControllerBase(string viewFolder) : Controller
{
    protected static bool IsValidId(string? id) => ObjectId.TryParse(id, out _);

    protected IActionResult Finish(EditResult result, string action)
    {
        if (result.Message.Length > 0)
            TempData[result.Outcome == Outcome.Success ? "Notice" : "Error"] = result.Message;
        return RedirectToAction(action);
    }

    public override ViewResult View(string? viewName, object? model)
    {
        var name = viewName ?? ControllerContext.ActionDescriptor.ActionName;
        return base.View($"~/Views/Admin/{viewFolder}/{name}.cshtml", model);
    }
}
