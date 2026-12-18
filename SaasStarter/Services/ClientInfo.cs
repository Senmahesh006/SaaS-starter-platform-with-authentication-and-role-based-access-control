namespace SaasStarter.Services;

public static class ClientInfo
{
    public static string? GetIpAddress(HttpContext? context) =>
        context?.Connection.RemoteIpAddress?.MapToIPv4().ToString();

    public static string GetUserAgent(HttpContext? context)
    {
        var ua = context?.Request.Headers.UserAgent.ToString();
        if (string.IsNullOrWhiteSpace(ua)) return "Unknown device";
        return ua.Length > 200 ? ua[..200] : ua;
    }
}
