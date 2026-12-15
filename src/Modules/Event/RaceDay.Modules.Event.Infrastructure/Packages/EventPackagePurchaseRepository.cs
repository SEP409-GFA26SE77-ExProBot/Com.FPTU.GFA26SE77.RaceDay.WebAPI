using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Packages;

public sealed class EventPackagePurchaseRepository(EventDbContext db) : IEventPackagePurchaseRepository
{
    public Task<EventPackagePurchase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.PackagePurchases.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventPackagePurchase>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
        => await db.PackagePurchases
            .Where(x => x.OrganizerUserId == organizerUserId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<int> CountByDurationMonthsAsync(int durationMonths, CancellationToken cancellationToken = default)
        => db.PackagePurchases.CountAsync(x => x.DurationMonths == durationMonths, cancellationToken);

    public Task<int> CountByParticipantCapAsync(int participantCap, CancellationToken cancellationToken = default)
        => db.PackagePurchases.CountAsync(x => x.ParticipantCap == participantCap, cancellationToken);

    public async Task<Dictionary<int, int>> CountGroupByDurationMonthsAsync(CancellationToken cancellationToken = default)
        => await db.PackagePurchases
            .GroupBy(x => x.DurationMonths)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public async Task<Dictionary<int, int>> CountGroupByParticipantCapAsync(CancellationToken cancellationToken = default)
        => await db.PackagePurchases
            .GroupBy(x => x.ParticipantCap)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public async Task AddAsync(EventPackagePurchase purchase, CancellationToken cancellationToken = default)
        => await db.PackagePurchases.AddAsync(purchase, cancellationToken);

    public void Update(EventPackagePurchase purchase)
        => db.PackagePurchases.Update(purchase);
}
