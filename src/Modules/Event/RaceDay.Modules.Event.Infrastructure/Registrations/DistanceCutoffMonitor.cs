using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

/// <summary>
/// Cut-off of each distance (Vietnam wall-clock: day of <see cref="EventDistance.EndsOn"/> + <c>EndAt</c>). When it passes and
/// the distance has not ended yet (no results, broom wagon not at the finish), the distance ends: runners still on course become
/// DNF and runners who never started become DNS. The event becomes Completed once every distance with runners has ended.
/// Distances without <c>EndAt</c> are left alone. A distance whose simulation run is live or waiting for the organizer to
/// commit is skipped until that run is committed, ended or expired, so its runners do not lose their results.
/// </summary>
public sealed class DistanceCutoffMonitor(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<DistanceCutoffMonitor> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    /// <summary>Same wait as the broom wagon sweep: late RFID uploads land before runners are set to DNF.</summary>
    public static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(2);
    /// <summary>Cut-offs older than this are ignored (old races that never published results).</summary>
    public static readonly TimeSpan LookBack = TimeSpan.FromHours(24);

    private static readonly RaceEventStatus[] ActiveStatuses =
        [RaceEventStatus.Approved, RaceEventStatus.RegistrationOpen, RaceEventStatus.Closed, RaceEventStatus.InProgress];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The seeder migrates the schema at startup; the first tick comes after one interval.
        using var timer = new PeriodicTimer(Interval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await TickAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Distance cut-off monitor tick failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task TickAsync(DateTime nowUtc, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var today = RaceLocalTime.Today(nowUtc);
        // Without its own day, an overnight cut-off is one day after the start day; the look-back adds one more.
        var fromDate = today.AddDays(-2);
        var rows = await (
                from race in db.RaceEvents.AsNoTracking()
                join distance in db.Distances.AsNoTracking() on race.Id equals distance.EventId
                where ActiveStatuses.Contains(race.Status) && distance.EndAt != null && distance.FinishedAtUtc == null
                      && (distance.EndDate ?? distance.StartDate ?? race.EventDate) >= fromDate
                      && (distance.EndDate ?? distance.StartDate ?? race.EventDate) <= today
                select new { race.EventDate, Distance = distance })
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            var distance = row.Distance;
            var cutoff = distance.EndAt!.Value;
            var cutoffUtc = RaceLocalTime.ToUtc(distance.EndsOn(row.EventDate), cutoff);
            if (nowUtc < cutoffUtc + GracePeriod || nowUtc - cutoffUtc > LookBack) continue;
            try
            {
                var simulation = scope.ServiceProvider.GetService<IActiveSimulationRoster>();
                if (simulation?.GetProtection(distance.EventId, distance.Id) is { Active: true }) continue;
                await EndDistanceAsync(scope.ServiceProvider, distance.EventId, distance.Id, cutoff, nowUtc, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not end distance {DistanceId} at its cut-off.", distance.Id);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    public static string DnfReason(TimeOnly cutoff)
        => $"Hết giờ cut-off lúc {cutoff.ToString("HH:mm", CultureInfo.InvariantCulture)}, VĐV chưa về đích (tự động).";

    private async Task EndDistanceAsync(
        IServiceProvider services, Guid eventId, Guid distanceId, TimeOnly cutoff, DateTime nowUtc, CancellationToken ct)
    {
        var closed = await services.GetRequiredService<IDistanceCompletion>()
            .FinishAsync(eventId, distanceId, new DistanceEnd(nowUtc, DnfReason(cutoff)), ct);
        logger.LogInformation(
            "Giải {EventId} cự ly {DistanceId}: hết cut-off, {Dnf} VĐV DNF và {Dns} VĐV DNS tự động.",
            eventId, distanceId,
            closed.Count(x => x.Change.Status == RaceStatus.DNF), closed.Count(x => x.Change.Status == RaceStatus.DNS));
    }
}
