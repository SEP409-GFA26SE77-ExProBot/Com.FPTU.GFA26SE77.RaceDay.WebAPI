using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Packages;

/// <summary>
/// Định kỳ mở/đóng ĐK theo <see cref="RaceEvent.RegistrationOpensAtUtc"/> /
/// <see cref="RaceEvent.RegistrationClosesAtUtc"/>.
/// </summary>
public sealed class RegistrationWindowHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<RegistrationWindowHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Registration window sweep failed.");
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

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var notifier = scope.ServiceProvider.GetService<RaceNotificationService>();

        var (opened, closed) = await SweepAsync(db, DateTime.UtcNow, ct, notifier);
        if (opened + closed > 0)
        {
            logger.LogInformation(
                "Registration window: opened {Opened}, closed {Closed}.",
                opened,
                closed);
        }
    }

    /// <summary>
    /// Một lượt quét: mở ĐK cho giải Approved tới giờ, đóng ĐK cho giải RegistrationOpen quá hạn.
    /// Tách static để test được với DbContext thật.
    /// </summary>
    public static async Task<(int Opened, int Closed)> SweepAsync(
        EventDbContext db,
        DateTime utcNow,
        CancellationToken ct = default,
        RaceNotificationService? notifier = null)
    {
        // Phải Include cự ly: TryAutoOpenRegistration kiểm tra "có cự ly + đủ dải BIB".
        // Thiếu Include thì _distances rỗng và giải không bao giờ tự mở.
        var toOpen = await db.RaceEvents
            .Include(e => e.Distances)
            .Where(e => e.Status == RaceEventStatus.Approved
                        && e.RegistrationOpensAtUtc != null
                        && e.RegistrationOpensAtUtc <= utcNow)
            .ToListAsync(ct);

        var toClose = await db.RaceEvents
            .Where(e => e.Status == RaceEventStatus.RegistrationOpen
                        && e.RegistrationClosesAtUtc != null
                        && e.RegistrationClosesAtUtc <= utcNow)
            .ToListAsync(ct);

        var openedEvents = new List<RaceEvent>();
        var closedEvents = new List<RaceEvent>();
        foreach (var race in toOpen)
        {
            if (race.TryAutoOpenRegistration(utcNow))
                openedEvents.Add(race);
        }

        foreach (var race in toClose)
        {
            if (race.TryAutoCloseRegistration(utcNow))
                closedEvents.Add(race);
        }

        if (openedEvents.Count + closedEvents.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            if (notifier is not null)
            {
                foreach (var race in openedEvents)
                {
                    await notifier.NotifyRegistrationWindowOpenedAsync(race, utcNow, ct);
                }

                foreach (var race in closedEvents)
                {
                    await notifier.NotifyRegistrationWindowClosedAsync(race, utcNow, ct);
                }
            }
        }

        return (openedEvents.Count, closedEvents.Count);
    }
}
