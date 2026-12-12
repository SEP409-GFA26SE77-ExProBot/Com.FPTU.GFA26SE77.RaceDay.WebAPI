using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

/// <summary>
/// Gun time of each distance (Vietnam wall-clock <c>EventDate</c> + distance <c>StartAt</c>, else event <c>StartTime</c>):
/// <list type="number">
/// <item>Confirmed runners who collected the kit become Running (<c>StartedAtUtc</c> = gun, marker only).</item>
/// <item><see cref="AutoDnsDelay"/> after the gun, once the distance has at least one start read (the reader works),
/// confirmed runners with no start read, no finish and no checkpoint passage become DNS (system).</item>
/// </list>
/// Distances without any start read keep the manual DNS flow.
/// </summary>
public sealed class RaceStartMonitor(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<RaceStartMonitor> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan AutoDnsDelay = TimeSpan.FromMinutes(5);
    /// <summary>Distances whose gun is older than this are ignored (finished races).</summary>
    public static readonly TimeSpan LookBack = TimeSpan.FromHours(24);

    private static readonly RaceEventStatus[] ActiveStatuses =
        [RaceEventStatus.Approved, RaceEventStatus.RegistrationOpen, RaceEventStatus.Closed];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The seeder migrates the schema at startup; wait one interval first.
        try
        {
            await Task.Delay(Interval, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Race start monitor tick failed.");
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

    public async Task TickAsync(DateTime nowUtc, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var today = RaceLocalTime.Today(nowUtc);
        var fromDate = today.AddDays(-1);
        var races = await db.RaceEvents
            .Include(x => x.Distances)
            .Where(x => ActiveStatuses.Contains(x.Status) && x.EventDate >= fromDate && x.EventDate <= today)
            .ToListAsync(ct);

        foreach (var race in races)
        {
            foreach (var distance in race.Distances)
            {
                if ((distance.StartAt ?? race.StartTime) is not { } start) continue;
                var gunUtc = RaceLocalTime.ToUtc(race.EventDate, start);
                if (gunUtc > nowUtc || nowUtc - gunUtc > LookBack) continue;
                try
                {
                    await ProcessDistanceAsync(scope.ServiceProvider, db, race, distance, gunUtc, start, nowUtc, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Race start monitor failed for distance {DistanceId}.", distance.Id);
                    db.ChangeTracker.Clear();
                }
            }
        }
    }

    private async Task ProcessDistanceAsync(
        IServiceProvider services, EventDbContext db, RaceEvent race, EventDistance distance,
        DateTime gunUtc, TimeOnly startTime, DateTime nowUtc, CancellationToken ct)
    {
        var runners = await db.Registrations
            .Where(x => x.EventId == race.Id
                        && x.DistanceId == distance.Id
                        && x.Status == RegistrationStatus.Confirmed
                        && (x.RaceStatus == RaceStatus.NotStarted || x.RaceStatus == RaceStatus.Running))
            .ToListAsync(ct);
        if (runners.Count == 0) return;

        var started = runners.Where(r => r.MarkGunStart(gunUtc)).ToList();

        var dns = new List<(EventRegistration Reg, RaceStatusChange Change)>();
        if (nowUtc >= gunUtc + AutoDnsDelay)
        {
            var readerWorks = await db.Registrations.AnyAsync(
                x => x.EventId == race.Id && x.DistanceId == distance.Id && x.StartChipAtUtc != null, ct);
            if (readerWorks)
            {
                var candidates = runners
                    .Where(r => r.StartChipAtUtc is null && r.FinishedAtUtc is null)
                    .Select(r => r.Id)
                    .ToArray();
                var withPassage = candidates.Length == 0
                    ? new HashSet<Guid>()
                    : (await db.RegistrationCheckpointPassages
                        .Where(p => candidates.Contains(p.RegistrationId))
                        .Select(p => p.RegistrationId)
                        .Distinct()
                        .ToListAsync(ct)).ToHashSet();
                foreach (var reg in runners.Where(r => candidates.Contains(r.Id) && !withPassage.Contains(r.Id)))
                {
                    if (reg.MarkAutoDns(nowUtc) is { } change)
                    {
                        db.RaceStatusChanges.Add(change);
                        dns.Add((reg, change));
                    }
                }
            }
        }

        if (started.Count == 0 && dns.Count == 0) return;
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Giải {EventId} cự ly {Distance}: {Started} VĐV chuyển Running theo giờ xuất phát, {Dns} VĐV DNS tự động.",
            race.Id, distance.Name, started.Count, dns.Count);

        var bus = services.GetService<IEventBus>();
        foreach (var reg in started)
        {
            await EventAudit.PublishAsync(bus, EventAudit.RunnerAutoStarted, null, "Registration", reg.Id,
                new { reg.EventId, reg.BibNumber, gunUtc }, ct);
        }

        foreach (var (reg, _) in dns)
        {
            await EventAudit.PublishAsync(bus, EventAudit.RunnerAutoDns, null, "Registration", reg.Id,
                new { reg.EventId, reg.BibNumber, reason = EventRegistration.AutoDnsReason }, ct);
        }

        await RaceDayNotifier.SendAsync(
            services.GetService<IOpsNotificationSink>(),
            logger,
            dns.Select(x => RaceDayNotifier.RaceStatus(x.Reg, race.Name, distance.Name, RaceStatus.DNS,
                x.Change.Reason, x.Change.ChangedAtUtc)).ToList(),
            ct);

        if (started.Count > 0 && services.GetService<RaceNotificationService>() is { } raceNotifier)
        {
            await raceNotifier.NotifyRaceStartedAsync(race, distance, started, gunUtc, startTime, nowUtc, ct);
        }
    }
}
