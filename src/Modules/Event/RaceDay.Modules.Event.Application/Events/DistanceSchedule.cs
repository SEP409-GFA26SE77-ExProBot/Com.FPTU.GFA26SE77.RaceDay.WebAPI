using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Application.Events;

/// <summary>Giờ xuất phát của cự ly theo UTC: ngày riêng của cự ly (không có thì ngày giải) + StartAt (không có thì StartTime của giải).</summary>
public static class DistanceSchedule
{
    public static DateTime? StartUtc(RaceEvent race, EventDistance distance)
        => (distance.StartAt ?? race.StartTime) is { } time
            ? RaceLocalTime.ToUtc(distance.StartsOn(race.EventDate), time)
            : null;
}
