namespace HeritageTrail.Web.Hosting.Authentication;

public static class VisitorAddress
{
    // ForwardedHeadersMiddleware has already validated the proxy. Never read raw headers here.
    public static string? Of(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        return ip?.IsIPv4MappedToIPv6 == true ? ip.MapToIPv4().ToString() : ip?.ToString();
    }
}
