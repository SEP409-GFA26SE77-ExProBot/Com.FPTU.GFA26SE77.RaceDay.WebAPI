using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

/// <summary>
/// Gun time of each distance that has not ended yet (see <see cref="DistanceSchedule"/>):
/// <list type="number">
/// <item>Confirmed runners who collected the kit become Running (<c>StartedAtUtc</c> = gun, marker only).</item>
/// <item><see cref="AutoDnsDelay"/> after the gun, once the distance has at least one start read (the reader works),
/// confirmed runners with no start read, no finish and no checkpoint passage become DNS (system).</item>
/// </list>
/// Distances without any start read keep the manual DNS flow.
/// Runners on the live simulation roster of the same event and distance are skipped for Auto DNS only.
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
    public const string AutoDnsUpdateTag = "AutoDnsConditionalUpdate";

    private static readonly RaceEventStatus[] ActiveStatuses =
        [RaceEventStatus.Approved, RaceEventStatus.RegistrationOpen, RaceEventStatus.Closed, RaceEventStatus.InProgress];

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
            .Where(x => ActiveStatuses.Contains(x.Status)
                        && x.Distances.Any(d => (d.StartDate ?? x.EventDate) >= fromDate && (d.StartDate ?? x.EventDate) <= today))
            .ToListAsync(ct);

        foreach (var race in races)
        {
            foreach (var distance in race.Distances)
            {
                if (distance.FinishedAtUtc is not null) continue;
                if ((distance.StartAt ?? race.StartTime) is not { } start) continue;
                if (DistanceSchedule.StartUtc(race, distance) is not { } gunUtc) continue;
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
        if (started.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation(
                "Giải {EventId} cự ly {Distance}: {Started} VĐV chuyển Running theo giờ xuất phát, {Dns} VĐV DNS tự động.",
                race.Id, distance.Name, started.Count, 0);

            var startBus = services.GetService<IEventBus>();
            foreach (var reg in started)
            {
                await EventAudit.PublishAsync(startBus, EventAudit.RunnerAutoStarted, null, "Registration", reg.Id,
                    new { reg.EventId, reg.BibNumber, gunUtc }, ct);
            }

            if (services.GetService<RaceNotificationService>() is { } raceNotifier)
            {
                await raceNotifier.NotifyRaceStartedAsync(race, distance, started, gunUtc, startTime, nowUtc, ct);
            }
        }

        if (nowUtc < gunUtc + AutoDnsDelay) return;

        var readerWorks = await db.Registrations.AnyAsync(
            x => x.EventId == race.Id && x.DistanceId == distance.Id && x.StartChipAtUtc != null, ct);
        if (!readerWorks) return;

        db.ChangeTracker.Clear();
        var live = await db.Registrations
            .Where(x => x.EventId == race.Id
                        && x.DistanceId == distance.Id
                        && x.Status == RegistrationStatus.Confirmed
                        && (x.RaceStatus == RaceStatus.NotStarted || x.RaceStatus == RaceStatus.Running)
                        && x.StartChipAtUtc == null
                        && x.FinishedAtUtc == null
                        && x.ResultSeconds == null)
            .ToListAsync(ct);
        if (live.Count == 0) return;

        var candidates = live.Select(r => r.Id).ToArray();
        var withPassage = (await db.RegistrationCheckpointPassages
            .Where(p => candidates.Contains(p.RegistrationId))
            .Select(p => p.RegistrationId)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

        var dns = new List<EventRegistration>();
        foreach (var reg in live.Where(r => !withPassage.Contains(r.Id)))
        {
            if (IsProtectedBySimulation(services, race.Id, distance.Id, reg.Id))
            {
                continue;
            }

            try
            {
                if (await TryApplyAutoDnsAsync(services, db, race.Id, distance.Id, reg, nowUtc, ct))
                {
                    dns.Add(reg);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Auto DNS persistence failed for registration {RegistrationId} on distance {DistanceId}.",
                    reg.Id, distance.Id);
                db.ChangeTracker.Clear();
            }
        }

        if (dns.Count == 0) return;
        logger.LogInformation(
            "Giải {EventId} cự ly {Distance}: {Started} VĐV chuyển Running theo giờ xuất phát, {Dns} VĐV DNS tự động.",
            race.Id, distance.Name, 0, dns.Count);

        var bus = services.GetService<IEventBus>();
        foreach (var reg in dns)
        {
            await EventAudit.PublishAsync(bus, EventAudit.RunnerAutoDns, null, "Registration", reg.Id,
                new { reg.EventId, reg.BibNumber, reason = EventRegistration.AutoDnsReason }, ct);
        }

        await RaceDayNotifier.SendAsync(
            services.GetService<IOpsNotificationSink>(),
            logger,
            dns.Select(reg => RaceDayNotifier.RaceStatus(reg, race.Name, distance.Name, RaceStatus.DNS,
                EventRegistration.AutoDnsReason, nowUtc)).ToList(),
            ct);
    }

    private bool IsProtectedBySimulation(
        IServiceProvider services, Guid eventId, Guid distanceId, Guid registrationId)
    {
        var enabled = SimulationFeatureFlag.IsEnabled(services.GetService<IConfiguration>()?["Simulation:Enabled"]);
        var roster = services.GetService<IActiveSimulationRoster>();
        if (roster is null)
        {
            if (enabled)
            {
                logger.LogError(
                    "Simulation is enabled but IActiveSimulationRoster is not registered. Auto DNS continues without simulation protection for event {EventId} distance {DistanceId}.",
                    eventId, distanceId);
            }

            return false;
        }

        try
        {
            return roster.IsProtected(eventId, distanceId, registrationId);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Simulation roster lookup failed for event {EventId} distance {DistanceId} registration {RegistrationId}. Auto DNS continues without simulation protection (fail-open).",
                eventId, distanceId, registrationId);
            return false;
        }
    }

    /// <summary>
    /// Re-read protection and persist DNS, history and timeline in one transaction.
    /// A concurrent RFID start, finish or passage wins; this method does not overwrite those writes.
    /// </summary>
    private async Task<bool> TryApplyAutoDnsAsync(
        IServiceProvider services,
        EventDbContext db,
        Guid eventId,
        Guid distanceId,
        EventRegistration reg,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (IsProtectedBySimulation(services, eventId, distanceId, reg.Id))
        {
            return false;
        }

        await db.Entry(reg).ReloadAsync(ct);
        if (reg.Status != RegistrationStatus.Confirmed
            || reg.RaceStatus is not (RaceStatus.NotStarted or RaceStatus.Running)
            || reg.StartChipAtUtc is not null
            || reg.FinishedAtUtc is not null
            || reg.ResultSeconds is not null)
        {
            return false;
        }

        if (await db.RegistrationCheckpointPassages.AnyAsync(p => p.RegistrationId == reg.Id, ct))
        {
            return false;
        }

        if (IsProtectedBySimulation(services, eventId, distanceId, reg.Id))
        {
            return false;
        }

        var expectedRaceStatus = reg.RaceStatus;
        if (reg.MarkAutoDns(nowUtc) is not { } change)
        {
            return false;
        }

        var pending = reg.TakePendingTimeline();
        db.Entry(reg).State = EntityState.Detached;
        db.Entry(change).State = EntityState.Detached;
        foreach (var step in pending)
        {
            db.Entry(step).State = EntityState.Detached;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var updated = await db.Registrations
                .TagWith(AutoDnsUpdateTag)
                .Where(x => x.Id == reg.Id
                            && x.EventId == eventId
                            && x.DistanceId == distanceId
                            && x.Status == RegistrationStatus.Confirmed
                            && x.RaceStatus == expectedRaceStatus
                            && x.StartChipAtUtc == null
                            && x.FinishedAtUtc == null
                            && x.ResultSeconds == null
                            && !db.RegistrationCheckpointPassages.Any(p => p.RegistrationId == x.Id))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.RaceStatus, RaceStatus.DNS)
                        .SetProperty(x => x.UpdatedAtUtc, nowUtc),
                    ct);
            if (updated != 1)
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return false;
            }

            db.RaceStatusChanges.Add(change);
            db.RegistrationTimeline.AddRange(pending);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
            return true;
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception)
            {
                // The original persistence error is the one the caller must see.
            }

            db.ChangeTracker.Clear();
            throw;
        }
    }
}
