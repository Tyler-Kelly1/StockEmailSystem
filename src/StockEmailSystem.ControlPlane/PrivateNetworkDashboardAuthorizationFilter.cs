using System.Net;
using System.Net.Sockets;
using Hangfire.Dashboard;

namespace StockEmailSystem.ControlPlane;

/// <summary>
/// Allows Hangfire Dashboard access only from loopback or private RFC1918 / Docker bridge networks.
/// ControlPlane is additionally bound strictly to 127.0.0.1:5100 on the host and never proxied by public Nginx.
/// </summary>
public sealed class PrivateNetworkDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        var remoteIp = httpContext.Connection.RemoteIpAddress;

        if (remoteIp is null)
        {
            return false;
        }

        if (IPAddress.IsLoopback(remoteIp))
        {
            return true;
        }

        if (remoteIp.IsIPv4MappedToIPv6)
        {
            remoteIp = remoteIp.MapToIPv4();
        }

        if (remoteIp.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = remoteIp.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || bytes[0] == 127;
        }

        if (remoteIp.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = remoteIp.GetAddressBytes();
            // fc00::/7 (Unique Local) or fe80::/10 (Link-Local)
            return (bytes[0] & 0xFE) == 0xFC
                || (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80);
        }

        return false;
    }
}
