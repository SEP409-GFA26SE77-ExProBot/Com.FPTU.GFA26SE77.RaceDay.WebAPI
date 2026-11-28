using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.Application.Abstractions;

/// <summary>Đình chỉ của Manager + các đơn kháng cáo (bảng event_suspensions / event_suspension_appeals).</summary>
public interface IEventSuspensionRepository
{
    /// <summary>Lần đình chỉ đang hiệu lực của giải (kèm kháng cáo), null nếu không có.</summary>
    Task<EventSuspension?> GetActiveByEventAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>Mọi lần đình chỉ của giải (kèm kháng cáo), mới nhất trước.</summary>
    Task<IReadOnlyList<EventSuspension>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default);

    Task<EventSuspension?> GetByAppealIdAsync(Guid appealId, CancellationToken cancellationToken = default);

    /// <summary>Tóm tắt kháng cáo của các lần đình chỉ đang hiệu lực, theo giải.</summary>
    Task<IReadOnlyDictionary<Guid, SuspensionAppealSummary>> GetActiveSummariesAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken = default);

    Task AddAsync(EventSuspension suspension, CancellationToken cancellationToken = default);

    void AddAppeal(EventSuspensionAppeal appeal);
}

public sealed record SuspensionAppealSummary(Guid SuspensionId, int AppealCount, bool HasPendingAppeal);
