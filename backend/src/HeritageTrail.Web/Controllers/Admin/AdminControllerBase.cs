using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using MongoDB.Bson;

namespace HeritageTrail.Web.Controllers.Admin;

[Authorize(Roles = DomainContracts.AdminRole)]
public abstract class AdminControllerBase(string viewFolder) : Controller
{
    /// <summary>MongoDB ids have a fixed form. Checking it first avoids an exception in the query.</summary>
    protected static bool IsValidId(string? id) => ObjectId.TryParse(id, out _);

    /// <summary>Refuses an edit form that lost its record id, which would otherwise create a copy.</summary>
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

    /// <summary>
    /// Adds the problems found by a service to those of the form, so the page lists all of them together.
    /// A field that already has a message keeps that one.
    /// </summary>
    protected void AddProblems(IEnumerable<EditResult> problems)
    {
        foreach (var group in problems.GroupBy(problem => problem.Field))
        {
            if (ModelState.GetFieldValidationState("Input." + group.Key) == ModelValidationState.Invalid) continue;
            foreach (var problem in group) ModelState.AddModelError("Input." + group.Key, problem.Message);
        }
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

    /// <summary>Shows the message on the next page. The redirect stops a refresh from sending the form twice.</summary>
    protected IActionResult Finish(EditResult result, string action)
    {
        if (result.Message.Length > 0)
            TempData[result.Outcome == Outcome.Success ? "Notice" : "Error"] = result.Message;
        return RedirectToAction(action);
    }

    /// <summary>Finds the view in the folder of this section of the admin.</summary>
    public override ViewResult View(string? viewName, object? model)
    {
        var name = viewName ?? ControllerContext.ActionDescriptor.ActionName;
        return base.View($"~/Views/Admin/{viewFolder}/{name}.cshtml", model);
    }
}
