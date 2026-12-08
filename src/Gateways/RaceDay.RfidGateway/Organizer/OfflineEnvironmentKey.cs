using System.Security.Cryptography;
using System.Text;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Khóa thư mục cho một WebAPI. Repo chưa có khóa môi trường sẵn;
/// URL được chấp nhận bằng <see cref="GatewayConfigRules.IsValidBaseUrl"/>, rồi băm cho tên thư mục.
/// Đổi host tunnel ra khóa khác, nên không trộn roster giữa hai backend.
/// Cùng URL sau khi bỏ slash cuối, chữ hoa host và cổng mặc định thì cùng một khóa.
/// </summary>
public static class OfflineEnvironmentKey
{
    public static bool TryCreate(string? baseUrl, out string key)
    {
        key = "";
        if (!TryNormalize(baseUrl, out var normalized))
        {
            return false;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        key = Convert.ToHexString(hash)[..16].ToLowerInvariant();
        return true;
    }

    public static bool TryNormalize(string? baseUrl, out string normalized)
    {
        normalized = "";
        if (!GatewayConfigRules.IsValidBaseUrl(baseUrl))
        {
            return false;
        }

        if (!Uri.TryCreate(baseUrl!.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        try
        {
            var builder = new UriBuilder(uri)
            {
                Scheme = uri.Scheme.ToLowerInvariant(),
                Host = uri.IdnHost.ToLowerInvariant(),
                Port = uri.IsDefaultPort ? -1 : uri.Port,
                Fragment = ""
            };
            var canonical = builder.Uri;
            var path = canonical.AbsolutePath.TrimEnd('/');
            normalized = canonical.GetLeftPart(UriPartial.Authority) + path + canonical.Query;
            return normalized.Length > 0;
        }
        catch (UriFormatException)
        {
            return false;
        }
    }
}
