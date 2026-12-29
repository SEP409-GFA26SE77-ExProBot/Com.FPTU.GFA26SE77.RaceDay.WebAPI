using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.KitPickup;

/// <summary>Effective kit pickup window. Null bounds = the event has no start time, so nothing is enforced.</summary>
public sealed record KitPickupWindow(DateTime? OpensAtUtc, DateTime? ClosesAtUtc, string? Location, bool IsDefault)
{
    public bool Contains(DateTime atUtc)
        => OpensAtUtc is not { } opens || ClosesAtUtc is not { } closes || atUtc >= opens && atUtc <= closes;
}

/// <summary>
/// Kit pickup rule (2026-11-28): the organizer sets opening/closing times; when not set, pickup opens
/// <see cref="DefaultLead"/> before the earliest start and closes at the start. Times are Vietnam wall-clock.
/// Check-in and kit handover must be inside the window for every role.
/// </summary>
public static class KitPickupPolicy
{
    public static readonly TimeSpan DefaultLead = TimeSpan.FromHours(3);
    public const string OutsideWindowCode = "KIT_OUTSIDE_WINDOW";

    public static void EnsureWithinWindow(KitPickupWindow window, DateTime atUtc, string operation)
    {
        if (window.Contains(atUtc)) return;
        throw new DomainException(
            $"Ngoài giờ {operation} ({ToLocalText(window.OpensAtUtc)?.Replace('T', ' ')} → "
            + $"{ToLocalText(window.ClosesAtUtc)?.Replace('T', ' ')}). Chỉ được {operation} trong khung giờ quy định.",
            OutsideWindowCode);
    }

    public static KitPickupWindow Resolve(RaceEvent race)
    {
        if (race.KitPickupOpensAt is { } opens && race.KitPickupClosesAt is { } closes)
        {
            return new KitPickupWindow(LocalToUtc(opens), LocalToUtc(closes), race.KitPickupLocation, IsDefault: false);
        }

        if (race.EarliestStartTime is not { } start)
        {
            return new KitPickupWindow(null, null, race.KitPickupLocation, IsDefault: true);
        }

        var startUtc = RaceLocalTime.ToUtc(race.EventDate, start);
        return new KitPickupWindow(startUtc - DefaultLead, startUtc, race.KitPickupLocation, IsDefault: true);
    }

    public static DateTime LocalToUtc(DateTime local)
        => RaceLocalTime.ToUtc(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));

    /// <summary>Vietnam wall-clock "yyyy-MM-ddTHH:mm" for forms.</summary>
    public static string? ToLocalText(DateTime? utc)
        => utc is { } value
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), RaceLocalTime.Zone)
                .ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : null;
}
