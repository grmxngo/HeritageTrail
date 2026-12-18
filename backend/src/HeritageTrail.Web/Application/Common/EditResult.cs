namespace HeritageTrail.Web.Application.Common;

// MVC attaches an error to the submitted field and keeps the original form values.
public sealed record EditResult(Outcome Outcome, string Field = "", string Message = "")
{
    public static EditResult Error(string message) => Invalid("", message);
    public static EditResult Notice(string message) => new(Outcome.Success, Message: message);
    public static EditResult Saved { get; } = new(Outcome.Success);
    public static EditResult Missing { get; } = new(Outcome.Missing);
    public static EditResult Invalid(string field, string message) => new(Outcome.Invalid, field, message);
}
