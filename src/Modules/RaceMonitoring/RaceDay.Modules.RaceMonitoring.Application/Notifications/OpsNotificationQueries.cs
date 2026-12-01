using MediatR;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.CutoffWarnings;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;

namespace RaceDay.Modules.RaceMonitoring.Application.Notifications;

/// <summary>SSE item for a stored race-day notification (event name <see cref="OpsNotificationStream.Kind"/>).</summary>
public sealed record OpsNotificationDto(
    Guid Id,
    Guid EventId,
    string EventName,
    string Type,
    Guid? RegistrationId,
    string? BibNumber,
    string? RunnerName,
    string? DistanceName,
    string? Detail,
    DateTime OccurredAtUtc) : IOpsStreamItem
{
    public string Kind => OpsNotificationStream.Kind;
}

public static class OpsNotificationStream
{
    /// <summary>SSE event name on <c>/race-monitoring/cutoff-warnings/stream</c>.</summary>
    public const string Kind = "OpsNotification";
}

public sealed record OpsNotificationEventDto(Guid EventId, string EventName, int Count);

public sealed record OpsNotificationListDto(
    IReadOnlyList<OpsNotificationDto> Items,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<OpsNotificationEventDto> Events);

public sealed record OpsNotificationFilter(IReadOnlyCollection<Guid> EventIds, string? Type, string? Search, int Page, int PageSize);

public sealed record OpsNotificationPage(IReadOnlyList<OpsNotificationDto> Items, int Total);

public interface IOpsNotificationRepository
{
    Task<IReadOnlyList<OpsNotificationEventDto>> SummarizeEventsAsync(CancellationToken cancellationToken = default);
    Task<OpsNotificationPage> ListAsync(OpsNotificationFilter filter, CancellationToken cancellationToken = default);
}

/// <param name="Type">Null for all, else one of <see cref="OpsNotificationTypes"/>.</param>
public sealed record ListOpsNotificationsQuery(Guid? EventId, string? Type, string? Search, int Page = 1, int PageSize = 50)
    : IRequest<OpsNotificationListDto>;

public sealed class ListOpsNotificationsQueryHandler(
    IOpsNotificationRepository notifications,
    CutoffWarningAccess access)
    : IRequestHandler<ListOpsNotificationsQuery, OpsNotificationListDto>
{
    public const int MaxPageSize = 100;

    public async Task<OpsNotificationListDto> Handle(ListOpsNotificationsQuery request, CancellationToken cancellationToken)
    {
        var viewer = access.CurrentViewer();
        if (request.EventId is { } eventId)
        {
            await access.EnsureCanManageAsync(eventId, viewer, cancellationToken);
        }

        var type = string.IsNullOrWhiteSpace(request.Type) ? null : request.Type.Trim();
        if (type is not null && !OpsNotificationTypes.All.Contains(type))
        {
            throw new RaceDay.Shared.Domain.Exceptions.DomainException("Loại thông báo không hợp lệ.");
        }

        var visible = new List<OpsNotificationEventDto>();
        foreach (var summary in await notifications.SummarizeEventsAsync(cancellationToken))
        {
            if (await access.CanManageAsync(summary.EventId, viewer, cancellationToken))
            {
                visible.Add(summary);
            }
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        Guid[] eventIds = request.EventId is { } selected ? [selected] : visible.Select(x => x.EventId).ToArray();
        var result = eventIds.Length == 0
            ? new OpsNotificationPage([], 0)
            : await notifications.ListAsync(
                new OpsNotificationFilter(eventIds, type, request.Search?.Trim(), page, pageSize), cancellationToken);
        return new OpsNotificationListDto(result.Items, result.Total, page, pageSize, visible);
    }
}
