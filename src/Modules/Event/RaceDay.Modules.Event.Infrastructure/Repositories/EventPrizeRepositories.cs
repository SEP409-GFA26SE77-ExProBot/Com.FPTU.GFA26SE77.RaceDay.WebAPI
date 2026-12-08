using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class EventPrizeTierRepository(EventDbContext db) : IEventPrizeTierRepository
{
    public async Task<IReadOnlyList<EventPrizeTier>> ListByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
        => await db.PrizeTiers.AsNoTracking()
            .Where(x => x.EventId == eventId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Rank)
            .ToListAsync(cancellationToken);

    public async Task ReplaceEventTiersAsync(
        Guid eventId,
        IReadOnlyList<EventPrizeTier> tiers,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.PrizeTiers
            .Where(x => x.EventId == eventId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            db.PrizeTiers.RemoveRange(existing);
        }

        if (tiers.Count > 0)
        {
            await db.PrizeTiers.AddRangeAsync(tiers, cancellationToken);
        }
    }
}

public sealed class EventPrizeAwardRepository(EventDbContext db) : IEventPrizeAwardRepository
{
    public Task<EventPrizeAward?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.PrizeAwards.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventPrizeAward>> ListActiveByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
        => await db.PrizeAwards.AsNoTracking()
            .Where(x => x.EventId == eventId && x.Status != PrizeAwardStatus.Cancelled)
            .OrderBy(x => x.DistanceName)
            .ThenBy(x => x.Rank)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventPrizeAward>> ListPendingBankByRunnerAsync(
        Guid runnerUserId,
        CancellationToken cancellationToken = default)
        => await db.PrizeAwards
            .Where(x => x.RunnerUserId == runnerUserId
                        && (x.Status == PrizeAwardStatus.Awarded || x.Status == PrizeAwardStatus.BankSubmitted))
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<EventPrizeAward> Items, int TotalCount)> SearchByEventPagedAsync(
        Guid eventId,
        Guid? distanceId,
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.PrizeAwards.AsNoTracking()
            .Where(x => x.EventId == eventId);

        if (distanceId.HasValue)
        {
            query = query.Where(x => x.DistanceId == distanceId.Value);
        }

        if (TryParseAwardStatus(status, out var parsed))
        {
            query = query.Where(x => x.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.RunnerName.ToLower().Contains(term)
                || (x.BibNumber != null && x.BibNumber.ToLower().Contains(term))
                || x.PrizeTitle.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.AwardedAtUtc)
            .ThenBy(x => x.Rank)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<(IReadOnlyList<(EventPrizeAward Award, string EventName)> Items, int TotalCount)> SearchByRunnerPagedAsync(
        Guid runnerUserId,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.PrizeAwards.AsNoTracking()
            .Where(x => x.RunnerUserId == runnerUserId && x.Status != PrizeAwardStatus.Cancelled);

        if (TryParseAwardStatus(status, out var parsed))
        {
            query = query.Where(x => x.Status == parsed);
        }

        var total = await query.CountAsync(cancellationToken);
        var awards = await query
            .OrderByDescending(x => x.AwardedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var eventIds = awards.Select(a => a.EventId).Distinct().ToList();
        var eventNames = eventIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.RaceEvents.AsNoTracking()
                .Where(e => eventIds.Contains(e.Id))
                .ToDictionaryAsync(e => e.Id, e => e.Name, cancellationToken);

        var items = awards
            .Select(a => (a, eventNames.TryGetValue(a.EventId, out var n) ? n : "Giải chạy"))
            .ToList();

        return (items, total);
    }

    public async Task<EventPrizeFinanceStats> GetEventStatsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var tierAmounts = await db.PrizeTiers.AsNoTracking()
            .Where(x => x.EventId == eventId)
            .Select(x => x.CashAmount)
            .ToListAsync(cancellationToken);

        var activeAwards = await db.PrizeAwards.AsNoTracking()
            .Where(x => x.EventId == eventId && x.Status != PrizeAwardStatus.Cancelled)
            .Select(x => new { x.Status, x.CashAmount })
            .ToListAsync(cancellationToken);

        var plannedBudget = tierAmounts.Sum();
        var awardedTotal = activeAwards.Sum(x => x.CashAmount);
        var paidTotal = activeAwards
            .Where(x => x.Status is PrizeAwardStatus.Paid or PrizeAwardStatus.ConfirmedByRunner)
            .Sum(x => x.CashAmount);
        var pendingPayTotal = Math.Max(0, awardedTotal - paidTotal);

        return new EventPrizeFinanceStats(
            plannedBudget,
            awardedTotal,
            paidTotal,
            pendingPayTotal,
            tierAmounts.Count,
            activeAwards.Count,
            activeAwards.Count(x => x.Status == PrizeAwardStatus.BankSubmitted),
            activeAwards.Count(x => x.Status == PrizeAwardStatus.Paid),
            activeAwards.Count(x => x.Status == PrizeAwardStatus.ConfirmedByRunner));
    }

    public async Task<RunnerPrizeStats> GetRunnerStatsAsync(
        Guid runnerUserId,
        CancellationToken cancellationToken = default)
    {
        var activeAwards = await db.PrizeAwards.AsNoTracking()
            .Where(x => x.RunnerUserId == runnerUserId && x.Status != PrizeAwardStatus.Cancelled)
            .Select(x => new { x.Status, x.CashAmount })
            .ToListAsync(cancellationToken);

        var received = activeAwards
            .Where(x => x.Status is PrizeAwardStatus.Paid or PrizeAwardStatus.ConfirmedByRunner)
            .Sum(x => x.CashAmount);
        var pending = activeAwards
            .Where(x => x.Status is PrizeAwardStatus.Awarded or PrizeAwardStatus.BankSubmitted)
            .Sum(x => x.CashAmount);

        return new RunnerPrizeStats(
            received,
            pending,
            activeAwards.Count,
            activeAwards.Count(x => x.Status == PrizeAwardStatus.Paid),
            activeAwards.Count(x => x.Status == PrizeAwardStatus.ConfirmedByRunner),
            activeAwards.Count(x => x.Status == PrizeAwardStatus.Awarded && x.CashAmount > 0));
    }

    public async Task AddRangeAsync(
        IEnumerable<EventPrizeAward> awards,
        CancellationToken cancellationToken = default)
        => await db.PrizeAwards.AddRangeAsync(awards, cancellationToken);

    public void Update(EventPrizeAward award) => db.PrizeAwards.Update(award);

    private static bool TryParseAwardStatus(string? raw, out PrizeAwardStatus status)
    {
        status = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        switch (raw.Trim().ToLowerInvariant())
        {
            case "awarded":
                status = PrizeAwardStatus.Awarded;
                return true;
            case "bank_submitted" or "banksubmitted":
                status = PrizeAwardStatus.BankSubmitted;
                return true;
            case "paid":
                status = PrizeAwardStatus.Paid;
                return true;
            case "confirmed" or "confirmed_by_runner" or "confirmedbyrunner":
                status = PrizeAwardStatus.ConfirmedByRunner;
                return true;
            case "cancelled" or "canceled":
                status = PrizeAwardStatus.Cancelled;
                return true;
            default:
                return false;
        }
    }
}
