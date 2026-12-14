using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Notifications;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Notifications;

public sealed class EfNotificationDispatchStore(EventDbContext db) : INotificationDispatchStore
{
    public Task<bool> HasBeenSentAsync(string dispatchKey, CancellationToken cancellationToken = default) =>
        db.NotificationDispatches.AsNoTracking().AnyAsync(x => x.DispatchKey == dispatchKey, cancellationToken);

    public async Task<HashSet<string>> ListSentKeysAsync(
        IReadOnlyCollection<string> dispatchKeys,
        CancellationToken cancellationToken = default)
    {
        if (dispatchKeys.Count == 0)
        {
            return [];
        }

        var keys = dispatchKeys.Distinct(StringComparer.Ordinal).ToList();
        var existing = await db.NotificationDispatches
            .AsNoTracking()
            .Where(x => keys.Contains(x.DispatchKey))
            .Select(x => x.DispatchKey)
            .ToListAsync(cancellationToken);

        return existing.ToHashSet(StringComparer.Ordinal);
    }

    public async Task RecordSentAsync(
        string dispatchKey,
        Guid? eventId,
        Guid userId,
        string notificationType,
        string channel,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        if (await HasBeenSentAsync(dispatchKey, cancellationToken))
        {
            return;
        }

        var row = NotificationDispatch.Create(dispatchKey, eventId, userId, notificationType, channel, utcNow);
        db.NotificationDispatches.Add(row);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(row).State = EntityState.Detached;
        }
    }
}
