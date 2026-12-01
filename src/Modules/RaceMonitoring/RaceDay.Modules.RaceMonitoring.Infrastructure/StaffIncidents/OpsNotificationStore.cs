using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.Notifications;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.StaffIncidents;

/// <summary>Stores race-day notifications and pushes them to the notification stream after saving.</summary>
public sealed class OpsNotificationStore(RaceMonitoringDbContext db, ICutoffWarningPublisher publisher)
    : IOpsNotificationSink, IOpsNotificationRepository
{
    public async Task RecordAsync(IReadOnlyCollection<OpsNotificationInput> items, CancellationToken cancellationToken = default)
    {
        if (items.Count == 0) return;
        var now = DateTime.UtcNow;
        var rows = items
            .Where(x => x.EventId != Guid.Empty && OpsNotificationTypes.All.Contains(x.Type))
            .Select(x => OpsNotification.Create(
                x.EventId, x.EventName, x.Type, x.RegistrationId, x.BibNumber, x.RunnerName, x.DistanceName,
                x.Detail, x.OccurredAtUtc.UtcDateTime, now))
            .ToList();
        if (rows.Count == 0) return;

        db.Set<OpsNotification>().AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var row in rows)
        {
            publisher.Publish(ToDto(row));
        }
    }

    public async Task<IReadOnlyList<OpsNotificationEventDto>> SummarizeEventsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.Set<OpsNotification>().AsNoTracking()
            .GroupBy(x => x.EventId)
            .Select(g => new { EventId = g.Key, EventName = g.Max(x => x.EventName), Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.Select(x => new OpsNotificationEventDto(x.EventId, x.EventName ?? string.Empty, x.Count)).ToList();
    }

    public async Task<OpsNotificationPage> ListAsync(OpsNotificationFilter filter, CancellationToken cancellationToken = default)
    {
        var ids = filter.EventIds.ToArray();
        var query = db.Set<OpsNotification>().AsNoTracking().Where(x => ids.Contains(x.EventId));
        if (filter.Type is { } type)
        {
            query = query.Where(x => x.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            query = query.Where(x =>
                (x.BibNumber != null && x.BibNumber.ToLower().Contains(s))
                || (x.RunnerName != null && x.RunnerName.ToLower().Contains(s))
                || (x.Detail != null && x.Detail.ToLower().Contains(s)));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.CreatedAtUtc)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);
        return new OpsNotificationPage(rows.Select(ToDto).ToList(), total);
    }

    private static OpsNotificationDto ToDto(OpsNotification x) => new(
        x.Id, x.EventId, x.EventName, x.Type, x.RegistrationId, x.BibNumber, x.RunnerName, x.DistanceName,
        x.Detail, x.OccurredAtUtc);
}
