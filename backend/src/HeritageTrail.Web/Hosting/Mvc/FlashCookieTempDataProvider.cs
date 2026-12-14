using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.WebUtilities;

namespace HeritageTrail.Web.Hosting.Mvc;

/// <summary>
/// Keeps the one-time messages a controller hands to the next page ("Site created.", "Cannot delete …") in a
/// small cookie, and nothing else.
/// </summary>
/// <remarks>
/// MVC passes such messages through <c>TempData["…"]</c>. The framework's default provider stores them in a
/// cookie too, but it also sends an expired "delete" cookie on every response that has no message. This provider
/// only writes a cookie when there is a message to carry, and only deletes it when a message was just consumed —
/// so an ordinary page response sets no cookie at all. Values are strings; the cookie is HttpOnly and SameSite=Lax.
/// </remarks>
public sealed class FlashCookieTempDataProvider : ITempDataProvider
{
    /// <summary>Own name, so the cookie is recognisable in the browser's developer tools.</summary>
    public const string CookieName = "ht.flash";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads the messages of the previous request. A missing or unreadable cookie means "no messages".
    /// </summary>
    public IDictionary<string, object> LoadTempData(HttpContext context)
    {
        var cookie = context.Request.Cookies[CookieName];
        if (string.IsNullOrEmpty(cookie))
        {
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var messages = JsonSerializer.Deserialize<Dictionary<string, string>>(WebEncoders.Base64UrlDecode(cookie), Json);
            return messages is null
                ? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                : messages.ToDictionary(message => message.Key, message => (object)message.Value, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            // A damaged cookie must not break the page: it is treated as empty and replaced on this response.
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Writes the messages for the next request, or clears the cookie when the last message was just read.
    /// With nothing to store and no cookie to clear — the normal case — no header is sent at all.
    /// </summary>
    public void SaveTempData(HttpContext context, IDictionary<string, object>? values)
    {
        var messages = values is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : values.ToDictionary(message => message.Key, message => message.Value?.ToString() ?? "", StringComparer.OrdinalIgnoreCase);
        var hadCookie = context.Request.Cookies.ContainsKey(CookieName);

        if (messages.Count == 0 && !hadCookie)
        {
            return;
        }

        var options = new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/"
        };

        if (messages.Count == 0)
        {
            context.Response.Cookies.Delete(CookieName, options);
            return;
        }

        // One day at most: a message is meant for the very next page.
        options.Expires = DateTimeOffset.UtcNow.AddDays(1);
        context.Response.Cookies.Append(CookieName, WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(messages, Json)), options);
    }
}
