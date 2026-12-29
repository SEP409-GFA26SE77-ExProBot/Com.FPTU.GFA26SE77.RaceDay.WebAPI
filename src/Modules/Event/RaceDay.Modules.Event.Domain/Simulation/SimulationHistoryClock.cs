using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Simulation;

/// <summary>UTC arithmetic for Simulation History. Microseconds stay integral.</summary>
public static class SimulationHistoryClock
{
    public const long TicksPerMicrosecond = 10;

    public static DateTime AddMicroseconds(DateTime startUtc, long microseconds)
    {
        if (microseconds < 0)
        {
            throw new DomainException("Thời gian giả lập không được âm.");
        }

        var utc = startUtc.Kind == DateTimeKind.Utc
            ? startUtc
            : DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        try
        {
            return DateTime.SpecifyKind(utc.AddTicks(checked(microseconds * TicksPerMicrosecond)), DateTimeKind.Utc);
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentOutOfRangeException)
        {
            throw new DomainException("Thời gian giả lập vượt quá phạm vi lưu trữ.");
        }
    }

    public static DateTime AddSeconds(DateTime startUtc, decimal seconds)
    {
        if (seconds < 0)
        {
            throw new DomainException("Kết quả finish không hợp lệ.");
        }

        var utc = startUtc.Kind == DateTimeKind.Utc
            ? startUtc
            : DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        try
        {
            return DateTime.SpecifyKind(utc.AddTicks(checked((long)(seconds * TimeSpan.TicksPerSecond))), DateTimeKind.Utc);
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentOutOfRangeException)
        {
            throw new DomainException("Mốc finish vượt quá phạm vi lưu trữ.");
        }
    }

    public static void EnsureFinite(double value, string field)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new DomainException($"{field} không hợp lệ.");
        }
    }
}
