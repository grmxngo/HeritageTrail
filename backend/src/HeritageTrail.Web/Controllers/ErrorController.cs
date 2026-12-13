using HeritageTrail.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HeritageTrail.Web.Controllers;

/// <summary>
/// The friendly error page of the backend (the admin console and the login page). Requests that fail with a
/// plain HTTP status are re-executed here by the status-code middleware (see HttpPipeline, step 9), and
/// unhandled exceptions are sent here by the exception handler (step 2).
/// </summary>
public sealed class ErrorController : Controller
{
    /// <summary>
    /// GET|POST|… /error/{code} — shows the page for one status code.
    /// </summary>
    /// <remarks>
    /// All verbs are accepted because status-code re-execution replays the original method: a POST that turned
    /// into 401 must not become 405 here.
    /// </remarks>
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS")]
    [Route("/error/{code:int}")]
    public IActionResult Index(int code)
    {
        // Only real error codes are passed through; anything else is shown as 500.
        Response.StatusCode = code is >= 400 and <= 599 ? code : 500;
        ViewData["Title"] = "Error " + code;

        // The message is in plain language for the visitor; the technical details are in the server log.
        return View(new ErrorShow
        {
            Code = code,
            Message = code switch
            {
                404 => "The page you asked for does not exist on this site.",
                403 => "You do not have permission to open this page.",
                _ => "Something went wrong on our side. Please try again."
            }
        });
    }
}
