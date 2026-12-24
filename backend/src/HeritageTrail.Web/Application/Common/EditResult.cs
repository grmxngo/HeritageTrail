namespace HeritageTrail.Web.Application.Common;

// MVC attaches an error to the submitted field and keeps the original form values.
public sealed record EditResult(Outcome Outcome, string Field = "", string Message = "")
{
    /// <summary>An error that belongs to the whole form, not to one field.</summary>
    public static EditResult Error(string message) => Invalid("", message);
    public static EditResult Notice(string message) => new(Outcome.Success, Message: message);
    public static EditResult Saved { get; } = new(Outcome.Success);
    public static EditResult Conflict { get; } = new(Outcome.Conflict, Message:
        "This record changed or the form is out of date. Your changes were not saved. Copy your draft and reopen the latest version.");
    public static EditResult Missing { get; } = new(Outcome.Missing);
    public static EditResult Invalid(string field, string message) => new(Outcome.Invalid, field, message);
}
