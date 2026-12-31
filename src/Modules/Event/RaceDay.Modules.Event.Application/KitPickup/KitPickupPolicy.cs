using RaceDay.Modules.Event.Application.Events;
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
/// Kit pickup rule: a runner follows the window of their distance. The distance's own window wins, then the common window the
/// organizer set for the event; when neither is set, pickup opens <see cref="DefaultLead"/> before the start and closes at
/// the start. Times are Vietnam wall-clock. Check-in and kit handover must be inside the window for every role.
/// </summary>
public static class KitPickupPolicy
{
    public static readonly TimeSpan DefaultLead = TimeSpan.FromHours(3);
    public const string OutsideWindowCode = "KIT_OUTSIDE_WINDOW";

    /// <summary>Throws outside the window of the distance; returns that window otherwise.</summary>
    public static KitPickupWindow EnsureWithinWindow(RaceEvent race, EventDistance distance, DateTime atUtc, string operation)
    {
        var window = Resolve(race, distance);
        if (window.Contains(atUtc)) return window;
        throw new DomainException(
            $"Ngoài giờ {operation} của cự ly «{distance.Name}» ({ToLocalText(window.OpensAtUtc)?.Replace('T', ' ')} → "
            + $"{ToLocalText(window.ClosesAtUtc)?.Replace('T', ' ')}). Chỉ được {operation} trong khung giờ quy định.",
            OutsideWindowCode);
    }

    /// <summary>Common window of the event: configured, or the default before the earliest start.</summary>
    public static KitPickupWindow Resolve(RaceEvent race)
        => Configured(race.KitPickupOpensAt, race.KitPickupClosesAt, race)
           ?? Default(race.EarliestStart is { } start ? LocalToUtc(start) : null, race);

    /// <summary>Window that applies to the runners of one distance.</summary>
    public static KitPickupWindow Resolve(RaceEvent race, EventDistance distance)
        => Configured(distance.CheckInOpensAt, distance.CheckInClosesAt, race)
           ?? Configured(race.KitPickupOpensAt, race.KitPickupClosesAt, race)
           ?? (DistanceSchedule.StartUtc(race, distance) is { } start ? Default(start, race) : Resolve(race));

    /// <summary>First opening over all distances. Null when nothing is enforced.</summary>
    public static DateTime? EarliestOpeningUtc(RaceEvent race)
        => race.Distances.Count == 0
            ? Resolve(race).OpensAtUtc
            : race.Distances.Min(distance => Resolve(race, distance).OpensAtUtc);

    private static KitPickupWindow? Configured(DateTime? opensAt, DateTime? closesAt, RaceEvent race)
        => opensAt is { } opens && closesAt is { } closes
            ? new KitPickupWindow(LocalToUtc(opens), LocalToUtc(closes), race.KitPickupLocation, IsDefault: false)
            : null;

    private static KitPickupWindow Default(DateTime? startUtc, RaceEvent race)
        => new(startUtc - DefaultLead, startUtc, race.KitPickupLocation, IsDefault: true);

    public static DateTime LocalToUtc(DateTime local)
        => RaceLocalTime.ToUtc(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));

    /// <summary>Vietnam wall-clock "yyyy-MM-ddTHH:mm" for forms.</summary>
    public static string? ToLocalText(DateTime? utc)
        => utc is { } value
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), RaceLocalTime.Zone)
                .ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : null;
}
