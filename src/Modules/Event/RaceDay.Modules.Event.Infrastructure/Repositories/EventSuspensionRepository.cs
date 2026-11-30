using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class EventSuspensionRepository(EventDbContext db) : IEventSuspensionRepository
{
    public Task<EventSuspension?> GetActiveByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
        => db.Suspensions
            .Include(x => x.Appeals)
            .Where(x => x.EventId == eventId && x.Status == EventSuspensionStatus.Active)
            .OrderByDescending(x => x.SuspendedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<EventSuspension>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await db.Suspensions.AsNoTracking()
            .Include(x => x.Appeals)
            .Where(x => x.EventId == eventId)
            .OrderByDescending(x => x.SuspendedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<EventSuspension?> GetByAppealIdAsync(Guid appealId, CancellationToken cancellationToken = default)
        => db.Suspensions
            .Include(x => x.Appeals)
            .FirstOrDefaultAsync(x => x.Appeals.Any(a => a.Id == appealId), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, SuspensionAppealSummary>> GetActiveSummariesAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken = default)
    {
        if (eventIds.Count == 0) return new Dictionary<Guid, SuspensionAppealSummary>();
        var rows = await db.Suspensions.AsNoTracking()
            .Where(x => eventIds.Contains(x.EventId) && x.Status == EventSuspensionStatus.Active)
            .Select(x => new
            {
                x.EventId,
                x.Id,
                x.SuspendedAtUtc,
                Count = x.Appeals.Count,
                Pending = x.Appeals.Any(a => a.Status == SuspensionAppealStatus.Pending)
            })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(r => r.EventId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var r = g.OrderByDescending(x => x.SuspendedAtUtc).First();
                    return new SuspensionAppealSummary(r.Id, r.Count, r.Pending);
                });
    }

    public async Task AddAsync(EventSuspension suspension, CancellationToken cancellationToken = default)
        => await db.Suspensions.AddAsync(suspension, cancellationToken);

    public void AddAppeal(EventSuspensionAppeal appeal) => db.SuspensionAppeals.Add(appeal);
}
