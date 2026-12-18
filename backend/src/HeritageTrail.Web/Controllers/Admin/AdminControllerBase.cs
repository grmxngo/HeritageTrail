using HeritageTrail.Web.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Controllers.Admin;

[Authorize(Roles = DomainContracts.AdminRole)]
public abstract class AdminControllerBase(string viewFolder) : Controller
{
    protected static bool IsValidId(string? id) => ObjectId.TryParse(id, out _);

    // Inserts report a write error. FindOneAndUpdate can report the same conflict as a command error.
    protected static bool IsDuplicateKey(MongoException error) =>
        error is MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey }
            or MongoCommandException { Code: 11000 };

    public override ViewResult View(string? viewName, object? model)
    {
        var name = viewName ?? ControllerContext.ActionDescriptor.ActionName;
        return base.View($"~/Views/Admin/{viewFolder}/{name}.cshtml", model);
    }
}
