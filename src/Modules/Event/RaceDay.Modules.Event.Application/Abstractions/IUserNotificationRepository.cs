using RaceDay.Modules.Event.Domain.Notifications;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IUserNotificationRepository
{
    Task AddAsync(UserNotification item, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<UserNotification> Items, int TotalCount, int UnreadCount)> ListByUserAsync(
        Guid userId,
        int page,
        int pageSize,
        bool onlyUnread,
        CancellationToken cancellationToken = default);

    Task<bool> MarkReadAsync(
        Guid userId,
        Guid notificationId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllReadAsync(
        Guid userId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default);
}
