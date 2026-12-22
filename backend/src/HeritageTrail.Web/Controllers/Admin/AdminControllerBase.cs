using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace HeritageTrail.Web.Controllers.Admin;

[Authorize(Roles = DomainContracts.AdminRole)]
public abstract class AdminControllerBase(string viewFolder) : Controller
{
    protected static bool IsValidId(string? id) => ObjectId.TryParse(id, out _);

    protected void CheckEditForm(string? id, long? revision, params string[] optionalFields)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            if (revision is null) return; // Creating a new record.
            Response.StatusCode = StatusCodes.Status400BadRequest;
            ModelState.AddModelError("", "This edit has no record ID. Copy your draft and reopen the latest version.");
            return;
        }
        CompleteForm("Input.", optionalFields);
    }

    // MVC binds both an empty field and an omitted field to null. These are full replacement
    // forms, so only an explicitly submitted blank may clear an optional value.
    protected bool CompleteForm(string prefix, params string[] fields)
    {
        if (fields.All(field => Request.Form.ContainsKey(prefix + field))) return true;
        Response.StatusCode = StatusCodes.Status400BadRequest;
        ModelState.AddModelError("", "The form was incomplete. Nothing was saved. Copy your draft and reopen the latest version.");
        return false;
    }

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
