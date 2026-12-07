namespace RaceDay.RfidGateway.Ypd202;

/// <summary>
/// Adapter đã xác minh lệnh đọc và đặt công suất, đơn vị dBm nguyên.
/// <see cref="Ypd202Reader"/> không triển khai giao diện này.
/// </summary>
public interface IRfPowerSession
{
    Task<int?> ReadPowerDbmAsync(CancellationToken cancellationToken);

    Task SetPowerDbmAsync(int dbm, CancellationToken cancellationToken);
}
