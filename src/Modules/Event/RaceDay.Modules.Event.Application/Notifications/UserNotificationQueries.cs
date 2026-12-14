using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Notifications;

public sealed record UserNotificationItemDto(
    Guid Id,
    Guid? EventId,
    string Category,
    string Title,
    string Body,
    string? ClickUrl,
    bool IsRead,
    DateTime? ReadAtUtc,
    DateTime CreatedAtUtc);

public sealed record MyNotificationsDto(
    int UnreadCount,
    int TotalCount,
    int Page,
    int PageSize,
    IReadOnlyList<UserNotificationItemDto> Items);

public sealed record GetMyNotificationsQuery(
    int Page = 1,
    int PageSize = 20,
    bool OnlyUnread = false) : IRequest<MyNotificationsDto>;

public sealed class GetMyNotificationsQueryHandler(
    IUserNotificationRepository repo,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetMyNotificationsQuery, MyNotificationsDto>
{
    public async Task<MyNotificationsDto> Handle(GetMyNotificationsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);
        var (items, totalCount, unreadCount) = await repo.ListByUserAsync(
            userId, page, pageSize, request.OnlyUnread, cancellationToken);

        return new MyNotificationsDto(
            unreadCount,
            totalCount,
            page,
            pageSize,
            items.Select(x => new UserNotificationItemDto(
                x.Id,
                x.EventId,
                x.Category,
                x.Title,
                x.Body,
                x.ClickUrl,
                x.IsRead,
                x.ReadAtUtc,
                x.CreatedAtUtc)).ToList());
    }
}

public sealed record MarkNotificationReadCommand(Guid NotificationId) : IRequest<bool>;

public sealed class MarkNotificationReadCommandHandler(
    IUserNotificationRepository repo,
    ICurrentUserAccessor currentUser) : IRequestHandler<MarkNotificationReadCommand, bool>
{
    public async Task<bool> Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        return await repo.MarkReadAsync(userId, request.NotificationId, DateTime.UtcNow, cancellationToken);
    }
}

public sealed record MarkAllNotificationsReadCommand() : IRequest<int>;

public sealed class MarkAllNotificationsReadCommandHandler(
    IUserNotificationRepository repo,
    ICurrentUserAccessor currentUser) : IRequestHandler<MarkAllNotificationsReadCommand, int>
{
    public async Task<int> Handle(MarkAllNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        return await repo.MarkAllReadAsync(userId, DateTime.UtcNow, cancellationToken);
    }
}
