using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class EventPrizeRepository(EventDbContext db) : IEventPrizeRepository
{
    public async Task<IReadOnlyList<EventPrize>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var rows = await (
                from p in db.Prizes.AsNoTracking()
                join d in db.Distances.AsNoTracking() on p.DistanceId equals d.Id
                where p.EventId == eventId
                select new { Prize = p, d.DistanceKm, d.Name })
            .ToListAsync(cancellationToken);
        return rows
            .OrderBy(x => x.DistanceKm)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Prize.Gender)
            .ThenBy(x => x.Prize.Rank)
            .Select(x => x.Prize)
            .ToList();
    }

    public async Task ReplaceForEventAsync(Guid eventId, IReadOnlyList<EventPrize> prizes, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Prizes.Where(p => p.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
        if (prizes.Count > 0)
        {
            db.Prizes.AddRange(prizes);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class EventPrizeAwardRepository(EventDbContext db) : IEventPrizeAwardRepository
{
    private IQueryable<EventPrizeAward> WithEvidence =>
        db.PrizeAwards.Include(a => a.Evidence.Where(e => e.AttachedAtUtc != null));

    public Task<EventPrizeAward?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => WithEvidence.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<EventPrizeAward?> GetByRegistrationIdAsync(Guid registrationId, CancellationToken cancellationToken = default)
        => WithEvidence.FirstOrDefaultAsync(x => x.RegistrationId == registrationId, cancellationToken);

    public async Task<IReadOnlyList<EventPrizeAward>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await WithEvidence.AsNoTracking()
            .Where(x => x.EventId == eventId)
            .OrderBy(x => x.DistanceId)
            .ThenBy(x => x.Gender)
            .ThenBy(x => x.Rank)
            .ToListAsync(cancellationToken);

    /// <summary>Tracked — dùng khi hủy công bố để xóa.</summary>
    public async Task<IReadOnlyList<EventPrizeAward>> ListByDistanceAsync(Guid distanceId, CancellationToken cancellationToken = default)
        => await db.PrizeAwards
            .Where(x => x.DistanceId == distanceId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventPrizeAward>> ListByRegistrationIdsAsync(
        IReadOnlyCollection<Guid> registrationIds, CancellationToken cancellationToken = default)
        => registrationIds.Count == 0
            ? []
            : await WithEvidence.AsNoTracking()
                .Where(x => registrationIds.Contains(x.RegistrationId))
                .ToListAsync(cancellationToken);

    public Task AddRangeAsync(IEnumerable<EventPrizeAward> awards, CancellationToken cancellationToken = default)
        => db.PrizeAwards.AddRangeAsync(awards, cancellationToken);

    public void RemoveRange(IEnumerable<EventPrizeAward> awards) => db.PrizeAwards.RemoveRange(awards);
}
