using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

public sealed class RegistrationTimelineQuery(EventDbContext db) : IRegistrationTimelineQuery
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<RegistrationTimelineItemDto>>> ListAsync(
        IReadOnlyCollection<Guid> registrationIds,
        CancellationToken cancellationToken = default)
    {
        if (registrationIds.Count == 0) return new Dictionary<Guid, IReadOnlyList<RegistrationTimelineItemDto>>();
        var ids = registrationIds.Distinct().ToArray();
        var rows = await db.RegistrationTimeline.AsNoTracking()
            .Where(x => ids.Contains(x.RegistrationId))
            .OrderBy(x => x.OccurredAtUtc)
            .Select(x => new { x.RegistrationId, x.Step, x.OccurredAtUtc, x.Note })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(x => x.RegistrationId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<RegistrationTimelineItemDto>)g
                    .Select(x => new RegistrationTimelineItemDto(
                        x.Step, DateTime.SpecifyKind(x.OccurredAtUtc, DateTimeKind.Utc), x.Note))
                    .ToList());
    }
}
