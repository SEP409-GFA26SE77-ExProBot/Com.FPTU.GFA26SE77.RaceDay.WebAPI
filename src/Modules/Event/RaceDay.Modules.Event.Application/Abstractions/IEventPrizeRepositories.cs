using RaceDay.Modules.Event.Domain.Prizes;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IEventPrizeRepository
{
    /// <summary>Giải thưởng của giải, theo cự ly → giới tính → hạng.</summary>
    Task<IReadOnlyList<EventPrize>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>Thay toàn bộ giải thưởng của giải (ExecuteDelete + AddRange), lưu ngay.</summary>
    Task ReplaceForEventAsync(Guid eventId, IReadOnlyList<EventPrize> prizes, CancellationToken cancellationToken = default);
}

public interface IEventPrizeAwardRepository
{
    Task<EventPrizeAward?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EventPrizeAward?> GetByRegistrationIdAsync(Guid registrationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventPrizeAward>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventPrizeAward>> ListByDistanceAsync(Guid distanceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventPrizeAward>> ListByRegistrationIdsAsync(
        IReadOnlyCollection<Guid> registrationIds, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<EventPrizeAward> awards, CancellationToken cancellationToken = default);
    void RemoveRange(IEnumerable<EventPrizeAward> awards);
}
