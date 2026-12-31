using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class EventOrganizerAccessQuery(EventDbContext db) : IEventOrganizerAccessQuery
{
    public async Task<EventOrganizerAccessInfo?> GetAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var race = await db.RaceEvents.AsNoTracking().Where(x => x.Id == eventId)
            .Select(x => new
            {
                x.Id, x.OrganizerUserId, x.Status, x.Name, x.EventDate, x.StartTime,
                x.KitPickupOpensAt, x.KitPickupClosesAt,
                Distances = x.Distances.Select(d => new { d.StartDate, d.StartAt, d.CheckInOpensAt, d.CheckInClosesAt }).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (race is null)
        {
            return null;
        }

        return new EventOrganizerAccessInfo(
            race.Id,
            race.OrganizerUserId,
            race.Status.ToString(),
            race.Name,
            ToUtc(RaceEvent.EarliestStartOf(race.EventDate, race.StartTime, race.Distances.Select(d => (d.StartDate, d.StartAt)))),
            ToUtc(race.KitPickupOpensAt),
            ToUtc(race.KitPickupClosesAt),
            race.Distances
                .Where(d => d.CheckInOpensAt.HasValue && d.CheckInClosesAt.HasValue)
                .Select(d => new EventCheckInWindow(ToUtc(d.CheckInOpensAt)!.Value, ToUtc(d.CheckInClosesAt)!.Value))
                .ToList());
    }

    /// <summary>Stored times are race-local (Vietnam) wall-clock times, not UTC.</summary>
    private static DateTimeOffset? ToUtc(DateTime? local)
        => local is { } value ? new DateTimeOffset(KitPickupPolicy.LocalToUtc(value)) : null;
}
