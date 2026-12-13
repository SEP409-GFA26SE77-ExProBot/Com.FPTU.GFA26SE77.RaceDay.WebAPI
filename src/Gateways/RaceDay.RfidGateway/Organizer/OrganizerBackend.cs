using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Backend của ứng dụng Organizer. CLI vẫn đọc Api:BaseUrl trong file cấu hình của nó.
/// </summary>
public static class OrganizerBackend
{
    public const string BaseUrl = "https://api.raceday.site";

    public static bool SameEnvironment(string? candidate)
    {
        return OfflineEnvironmentKey.TryCreate(BaseUrl, out var official)
            && OfflineEnvironmentKey.TryCreate(candidate, out var other)
            && string.Equals(official, other, StringComparison.Ordinal);
    }

    /// <summary>
    /// Khóa chỉ được gửi khi file đang mở đã thuộc đúng môi trường chính thức sau khi chuẩn hóa URL.
    /// </summary>
    public static string? ServiceKeyForSession(string? storedBaseUrl, string? serviceKey)
    {
        if (!SameEnvironment(storedBaseUrl) || string.IsNullOrWhiteSpace(serviceKey))
        {
            return null;
        }

        return serviceKey.Trim();
    }

    public static GatewayRuntimeOptions ForOrganizerSession(GatewayRuntimeOptions loaded)
    {
        var serviceKey = ServiceKeyForSession(loaded.BaseUrl, loaded.ServiceKey);
        if (serviceKey is null)
        {
            throw new InvalidOperationException(
                "Đầu đọc chưa ghép với RaceDay. Hãy ghép lại trước khi chạy Gateway.");
        }

        return loaded with { BaseUrl = BaseUrl, ServiceKey = serviceKey };
    }

    /// <summary>
    /// Ghi URL chính thức. Khóa của môi trường khác bị xóa trong cùng một lần ghi.
    /// Host, cổng và ReaderId giữ nguyên.
    /// </summary>
    public static bool Retarget(JsonObject draft)
    {
        var current = GatewayConfigLoader.ReadString(draft, "Api", "BaseUrl");
        var foreign = !SameEnvironment(current);
        if (foreign)
        {
            GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", "");
        }

        GatewayConfigLoader.SetString(draft, "Api", "BaseUrl", BaseUrl);
        return foreign;
    }
}
