using System.Net;

namespace UnifiedPOS.API.Infrastructure;

/// <summary>Who a request counts against for rate limiting.</summary>
public static class ClientKey
{
    public const string Header = "X-Client-IP";
    public const string Visitor = "visitor:";

    public static string Of(HttpContext context, IReadOnlySet<IPAddress> trustedProxies)
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote != null && trustedProxies.Contains(remote)
            && IPAddress.TryParse(context.Request.Headers[Header].ToString(), out var visitor))
            return Visitor + visitor;
        return remote?.ToString() ?? "unknown";
    }
}
