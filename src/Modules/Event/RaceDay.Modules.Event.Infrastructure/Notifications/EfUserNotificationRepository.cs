using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Notifications;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Notifications;

public sealed class EfUserNotificationRepository(EventDbContext db) : IUserNotificationRepository
{
    public async Task AddAsync(UserNotification item, CancellationToken cancellationToken = default)
    {
        db.UserNotifications.Add(item);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<UserNotification> Items, int TotalCount, int UnreadCount)> ListByUserAsync(
        Guid userId,
        int page,
        int pageSize,
        bool onlyUnread,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = db.UserNotifications
            .AsNoTracking()
            .Where(x => x.UserId == userId);

        var unreadCount = await baseQuery.CountAsync(x => !x.IsRead, cancellationToken);
        var filtered = onlyUnread ? baseQuery.Where(x => !x.IsRead) : baseQuery;
        var totalCount = onlyUnread ? unreadCount : await filtered.CountAsync(cancellationToken);

        var items = await filtered
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount, unreadCount);
    }

    public async Task<bool> MarkReadAsync(
        Guid userId,
        Guid notificationId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default)
    {
        var updated = await db.UserNotifications
            .Where(x => x.UserId == userId && x.Id == notificationId && !x.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAtUtc, readAtUtc),
                cancellationToken);
        return updated > 0;
    }

    public Task<int> MarkAllReadAsync(
        Guid userId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default) =>
        db.UserNotifications
            .Where(x => x.UserId == userId && !x.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAtUtc, readAtUtc),
                cancellationToken);
}
