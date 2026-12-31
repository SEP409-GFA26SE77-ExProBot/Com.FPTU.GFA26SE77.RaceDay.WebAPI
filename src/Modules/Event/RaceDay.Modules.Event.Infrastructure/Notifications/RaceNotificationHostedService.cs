using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Notifications;

/// <summary>
/// Worker chạy mỗi 60 giây để gửi nhắc nhở (Kit Pickup, T-1 ngày, T-60m trước xuất phát)
/// qua Gmail + FCM dựa trên RaceNotificationService và notification_dispatches (chống gửi trùng).
/// </summary>
public sealed class RaceNotificationHostedService(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<RaceNotificationHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private static readonly RaceEventStatus[] ActiveStatuses =
        [RaceEventStatus.Approved, RaceEventStatus.RegistrationOpen, RaceEventStatus.Closed, RaceEventStatus.InProgress];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepOnceAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Race notification reminder sweep failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task<int> SweepOnceAsync(DateTime utcNow, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var notifier = scope.ServiceProvider.GetService<RaceNotificationService>();
        if (notifier is null)
        {
            return 0;
        }

        var activeRaces = await db.RaceEvents
            .AsNoTracking()
            .Include(x => x.Distances)
            .Where(x => ActiveStatuses.Contains(x.Status))
            .ToListAsync(ct);

        if (activeRaces.Count == 0)
        {
            return 0;
        }

        var sent = await notifier.SweepScheduledRemindersAsync(
            activeRaces,
            async (eventId, token) => await db.Registrations
                .AsNoTracking()
                .Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Confirmed)
                .ToListAsync(token),
            utcNow,
            ct);

        if (sent > 0)
        {
            logger.LogInformation("Race notification sweep dispatched {Count} reminder(s).", sent);
        }

        return sent;
    }
}
