namespace RaceDay.RfidGateway.Timing;

/// <summary>Poll hoặc lệnh gateway bị máy chủ từ chối rõ ràng. Không kèm thân phản hồi.</summary>
public sealed class RfidGatewayRejectedException(int statusCode)
    : Exception(statusCode == 401
        ? "Máy chủ từ chối quyền đầu đọc."
        : "Máy chủ từ chối lệnh đọc.")
{
    public int StatusCode { get; } = statusCode;
}
