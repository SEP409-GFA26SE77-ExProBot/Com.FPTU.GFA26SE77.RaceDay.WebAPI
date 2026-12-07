namespace RaceDay.RfidGateway.Ypd202;

/// <summary>
/// Kết quả đọc lại công suất sau khi bắt đầu quét hoặc nối lại.
/// <see cref="Verified"/> chỉ đúng khi thiết bị trả về đúng <see cref="CheckpointPower.TargetDbm"/>.
/// </summary>
public sealed record CheckpointPowerReport(bool Verified, int? Dbm, string? Error)
{
    /// <summary>Phần ghi sau "Đang quét checkpoint". Null khi adapter không hỗ trợ công suất.</summary>
    public string? Display =>
        Verified ? $"{CheckpointPower.TargetDbm} dBm"
        : Error is not null && Dbm is int dbm ? $"{Error} ({dbm} dBm)"
        : Error ?? (Dbm is int value ? $"{value} dBm" : null);
}

/// <summary>
/// Đọc công suất hiện tại. Nếu khác 23 dBm thì đặt 23 rồi đọc lại.
/// Lỗi đặt hoặc đọc lại không được báo là đã đạt 23.
/// </summary>
public static class CheckpointPower
{
    public const int TargetDbm = 23;

    public static async Task<CheckpointPowerReport> ApplyAsync(
        IRfPowerSession session,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int? current;
        try
        {
            current = await session.ReadPowerDbmAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CheckpointPowerReport(false, null, ex.Message);
        }

        if (current == TargetDbm)
        {
            return new CheckpointPowerReport(true, current, null);
        }

        try
        {
            await session.SetPowerDbmAsync(TargetDbm, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CheckpointPowerReport(false, current, ex.Message);
        }

        int? readBack;
        try
        {
            readBack = await session.ReadPowerDbmAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CheckpointPowerReport(false, current, ex.Message);
        }

        return readBack == TargetDbm
            ? new CheckpointPowerReport(true, readBack, null)
            : new CheckpointPowerReport(false, readBack, null);
    }
}
