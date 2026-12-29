using System.Globalization;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Registrations;

/// <summary>
/// Result time rule shared by live finish, manual results and simulation: seconds kept to a hundredth
/// (2 decimals, AwayFromZero) and shown as HH:mm:ss.ff. Ranking compares this same value.
/// </summary>
public static class ResultTime
{
    public const int Decimals = 2;

    public static decimal RoundBetween(DateTime startUtc, DateTime finishUtc)
        => Round((finishUtc - startUtc).Ticks / (decimal)TimeSpan.TicksPerSecond);

    public static decimal RoundElapsed(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || Math.Abs(seconds) > TimeSpan.MaxValue.TotalSeconds)
        {
            throw new DomainException("Kết quả finish không hợp lệ.");
        }

        return Round((decimal)seconds);
    }

    /// <summary>Start + result without going through double, so the finish keeps the exact hundredth.</summary>
    public static DateTime AddTo(DateTime startUtc, decimal resultSeconds)
        => startUtc.AddTicks((long)(resultSeconds * TimeSpan.TicksPerSecond));

    /// <summary>HH:mm:ss.ff, for example 00:45:12.34. Hours can exceed 24.</summary>
    public static string Format(decimal resultSeconds)
    {
        var hundredths = (long)Math.Round(resultSeconds * 100, MidpointRounding.AwayFromZero);
        var seconds = hundredths / 100;
        return string.Create(CultureInfo.InvariantCulture,
            $"{seconds / 3600:D2}:{seconds / 60 % 60:D2}:{seconds % 60:D2}.{hundredths % 100:D2}");
    }

    private static decimal Round(decimal seconds)
        => seconds < 0
            ? throw new DomainException("Kết quả finish không hợp lệ.")
            : Math.Round(seconds, Decimals, MidpointRounding.AwayFromZero);
}
