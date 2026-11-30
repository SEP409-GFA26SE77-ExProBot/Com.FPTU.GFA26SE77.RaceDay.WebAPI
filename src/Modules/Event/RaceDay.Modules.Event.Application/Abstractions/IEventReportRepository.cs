using RaceDay.Modules.Event.Domain.Reports;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IEventReportRepository
{
    Task<EventReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(EventReport report, CancellationToken cancellationToken = default);
    Task<int> CountOpenAsync(Guid eventId, Guid reporterUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventReport>> ListMineAsync(Guid reporterUserId, Guid? eventId, CancellationToken cancellationToken = default);

    /// <summary>Danh sách cho Manager, mới nhất trước. Search = tiêu đề, nội dung, tên/email người gửi.</summary>
    Task<(IReadOnlyList<EventReport> Items, int Total, int OpenCount)> SearchAsync(
        EventReportStatus? status, Guid? eventId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
}
