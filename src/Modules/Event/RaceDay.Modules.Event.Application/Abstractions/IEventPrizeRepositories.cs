using RaceDay.Modules.Event.Domain.Prizes;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IEventPrizeTierRepository
{
    Task<IReadOnlyList<EventPrizeTier>> ListByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task ReplaceEventTiersAsync(
        Guid eventId,
        IReadOnlyList<EventPrizeTier> tiers,
        CancellationToken cancellationToken = default);
}

public interface IEventPrizeAwardRepository
{
    Task<EventPrizeAward?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EventPrizeAward>> ListActiveByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EventPrizeAward>> ListPendingBankByRunnerAsync(
        Guid runnerUserId,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<EventPrizeAward> Items, int TotalCount)> SearchByEventPagedAsync(
        Guid eventId,
        Guid? distanceId,
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<(EventPrizeAward Award, string EventName)> Items, int TotalCount)> SearchByRunnerPagedAsync(
        Guid runnerUserId,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<EventPrizeFinanceStats> GetEventStatsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<RunnerPrizeStats> GetRunnerStatsAsync(
        Guid runnerUserId,
        CancellationToken cancellationToken = default);

    Task AddRangeAsync(
        IEnumerable<EventPrizeAward> awards,
        CancellationToken cancellationToken = default);

    void Update(EventPrizeAward award);
}

public sealed record EventPrizeFinanceStats(
    decimal PlannedBudget,
    decimal AwardedTotal,
    decimal PaidTotal,
    decimal PendingPayTotal,
    int TierCount,
    int AwardCount,
    int BankSubmittedCount,
    int PaidCount,
    int ConfirmedCount);

public sealed record RunnerPrizeStats(
    decimal TotalReceivedAmount,
    decimal PendingAmount,
    int TotalAwards,
    int PaidCount,
    int ConfirmedCount,
    int AwaitingBankCount);
