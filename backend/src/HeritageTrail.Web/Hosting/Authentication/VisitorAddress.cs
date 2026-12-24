using System.Net;
using System.Net.Sockets;

namespace HeritageTrail.Web.Hosting.Authentication;

/// <summary>
/// The network address of a visitor. The API sees every visitor through the web server, which writes the real address
/// in X-Forwarded-For and replaces whatever a browser put there (frontend/server.mjs).
/// </summary>
public static class VisitorAddress
{
    /// <summary>Reads the header only from this computer or a private network, where the web server runs.</summary>
    public static string? Of(HttpContext context)
    {
        var peer = Plain(context.Connection.RemoteIpAddress);
        return peer is not null && IsNear(peer) && IPAddress.TryParse(context.Request.Headers["X-Forwarded-For"], out var visitor)
            ? Plain(visitor)!.ToString() : peer?.ToString();
    }

    private static IPAddress? Plain(IPAddress? address) => address?.IsIPv4MappedToIPv6 == true ? address.MapToIPv4() : address;

    private static bool IsNear(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6) return address.IsIPv6UniqueLocal;
        var part = address.GetAddressBytes();
        return part[0] == 10 || (part[0] == 172 && part[1] is >= 16 and < 32) || (part[0] == 192 && part[1] == 168);
    }
}
