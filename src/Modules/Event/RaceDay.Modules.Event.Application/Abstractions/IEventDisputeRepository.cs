using RaceDay.Modules.Event.Application.Disputes;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IRecentJoinedEventQuery
{
    Task<RunnerPageDto<RecentJoinedEventDto>> ListAsync(
        Guid runnerUserId, DateOnly today, int page, int pageSize,
        CancellationToken cancellationToken = default);
    Task<RecentJoinedEventDto?> GetAsync(
        Guid runnerUserId, Guid eventId, DateOnly today, CancellationToken cancellationToken = default);
}
