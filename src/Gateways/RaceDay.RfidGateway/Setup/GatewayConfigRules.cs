using System.Globalization;
using System.Net;

namespace RaceDay.RfidGateway.Setup;

public static class GatewayConfigRules
{
    public const int DefaultPort = 8899;

    public static bool IsValidHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var value = host.Trim();
        if (value.Length > 253 || value.Contains('/') || value.Contains('\\') || value.Contains(' '))
        {
            return false;
        }

        if (IPAddress.TryParse(value, out _))
        {
            return true;
        }

        return Uri.CheckHostName(value) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6;
    }

    public static bool IsValidPort(int port) => port is >= 1 and <= 65535;

    public static bool TryParsePort(string? raw, out int port)
    {
        port = 0;
        return !string.IsNullOrWhiteSpace(raw)
            && int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
            && IsValidPort(port);
    }

    public static bool IsValidBaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(uri.Host);
    }

    /// <summary>https mọi host. http chỉ khi host là loopback, để máy dev gọi API local.</summary>
    public static bool IsPairingBaseUrl(string? url)
    {
        if (!IsValidBaseUrl(url) || !Uri.TryCreate(url!.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return true;
        }

        return uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
    }

    public static bool IsValidReaderId(string? readerId)
    {
        if (string.IsNullOrWhiteSpace(readerId))
        {
            return false;
        }

        var value = readerId.Trim();
        if (value.Length is < 1 or > 128)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
            {
                continue;
            }

            return false;
        }

        return true;
    }

    public static string MaskServiceKey(string? serviceKey) =>
        string.IsNullOrWhiteSpace(serviceKey) ? "(chưa cấu hình)" : "(đã cấu hình)";

    public static string ShowValue(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "(chưa có)" : value.Trim();
}
