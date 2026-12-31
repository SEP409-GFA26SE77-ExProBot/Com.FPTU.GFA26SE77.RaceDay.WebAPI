using System.Globalization;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.RaceMonitoring.Application.BroomWagon;

/// <summary>Broom arrivals are rows of race_monitoring.staff_incidents with Kind = BroomCheckpoint.</summary>
public interface IBroomArrivalRepository
{
    Task<bool> ExistsAsync(Guid eventId, Guid checkpointId, CancellationToken cancellationToken = default);

    /// <summary>Saves a new arrival. False when another sample recorded the same checkpoint first.</summary>
    Task<bool> TryAddAsync(StaffIncident arrival, CancellationToken cancellationToken = default);

    /// <summary>Arrivals not swept yet that happened at or before <paramref name="arrivedAtOrBeforeUtc"/>, oldest first.</summary>
    Task<IReadOnlyList<StaffIncident>> ListPendingDnfAsync(DateTime arrivedAtOrBeforeUtc, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// First broom wagon GPS sample near a checkpoint of a started distance = the broom reached it. Start checkpoints,
/// races not started yet and checkpoints already reached are ignored.
/// </summary>
public sealed class BroomWagonArrivalSink(
    IEventCutoffScheduleQuery schedule,
    IBroomArrivalRepository arrivals,
    ILogger<BroomWagonArrivalSink> logger,
    IOpsNotificationSink? notifications = null) : IBroomWagonArrivalSink
{
    public async Task<string?> RecordProximityAsync(BroomCheckpointProximity proximity, CancellationToken cancellationToken = default)
    {
        var capturedAt = proximity.CapturedAtUtc.UtcDateTime;
        var today = RaceLocalTime.Today(capturedAt);
        var raceEvent = (await schedule.ListRaceDayEventsAsync(today.AddDays(-1), today, cancellationToken))
            .FirstOrDefault(e => e.EventId == proximity.Staff.EventId);
        var distance = raceEvent?.Distances.FirstOrDefault(d => d.DistanceId == proximity.DistanceId);
        var checkpoint = distance?.Checkpoints.FirstOrDefault(c =>
            string.Equals(c.ExternalId, proximity.CourseCheckpointId, StringComparison.Ordinal));
        if (raceEvent is null || distance is null || checkpoint is null
            || string.Equals(checkpoint.Type, "Start", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Before the gun the broom may be parked near a checkpoint; that must not count as passing it.
        if (BroomSweep.StartUtc(raceEvent, distance) is not { } startUtc || capturedAt < startUtc)
        {
            return null;
        }

        if (await arrivals.ExistsAsync(raceEvent.EventId, checkpoint.CheckpointId, cancellationToken))
        {
            return null;
        }

        var label = BroomSweep.Label(distance, checkpoint);
        var staff = proximity.Staff;
        var arrival = StaffIncident.BroomArrived(
            new StaffIncidentAuthor(staff.EventId, staff.UserId, staff.Name, staff.Role, staff.ZoneName),
            distance.DistanceId,
            checkpoint.CheckpointId,
            label,
            new StaffIncidentLocation(proximity.Location.Latitude, proximity.Location.Longitude, proximity.Location.AccuracyMeters),
            capturedAt);
        if (!await arrivals.TryAddAsync(arrival, cancellationToken))
        {
            return null;
        }

        logger.LogInformation("Xe chốt đoàn {UserId} tới {Checkpoint} giải {EventId}.", staff.UserId, label, raceEvent.EventId);
        if (notifications is not null)
        {
            try
            {
                await notifications.RecordAsync(
                [
                    new OpsNotificationInput(raceEvent.EventId, raceEvent.EventName, OpsNotificationTypes.BroomArrived,
                        null, null, null, distance.Name, $"{label} · {staff.Name}", capturedAt)
                ], cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Không ghi được thông báo xe chốt đoàn giải {EventId}.", raceEvent.EventId);
            }
        }

        return label;
    }
}

public static class BroomSweep
{
    public static DateTime? StartUtc(EventCutoffSchedule raceEvent, EventCutoffDistance distance)
        => (distance.StartAt ?? raceEvent.EventStartTime) is { } start
            ? RaceLocalTime.ToUtc(distance.StartDate ?? raceEvent.EventDate, start)
            : null;

    public static string Label(EventCutoffDistance distance, EventCutoffCheckpoint checkpoint)
        => $"{distance.Name} · {checkpoint.Name} (km {checkpoint.Km.ToString("0.##", CultureInfo.InvariantCulture)})";

    public static string DnfReason(string checkpointName, DateTime arrivedAtUtc)
        => $"Xe chốt đoàn qua {checkpointName} lúc "
           + TimeZoneInfo.ConvertTimeFromUtc(arrivedAtUtc, RaceLocalTime.Zone).ToString("HH:mm", CultureInfo.InvariantCulture)
           + ", VĐV chưa qua checkpoint này.";
}

/// <summary>
/// Sent by the cut-off monitor each tick. For every broom arrival older than the grace period, sets runners of that
/// distance who are still Running and have no passage at this checkpoint or a later one to DNF, then records the BIBs.
/// At the finish checkpoint the distance also ends.
/// </summary>
public sealed record ApplyBroomDnfCommand(DateTime NowUtc, TimeSpan GracePeriod) : IRequest<int>;

public sealed class ApplyBroomDnfCommandHandler(
    IBroomArrivalRepository arrivals,
    IEventCutoffScheduleQuery schedule,
    ICheckpointScanRepository scans,
    IBroomDnfWriter dnf,
    ILogger<ApplyBroomDnfCommandHandler> logger,
    IDistanceFinisher? finisher = null) : IRequestHandler<ApplyBroomDnfCommand, int>
{
    public async Task<int> Handle(ApplyBroomDnfCommand request, CancellationToken cancellationToken)
    {
        var pending = await arrivals.ListPendingDnfAsync(request.NowUtc - request.GracePeriod, cancellationToken);
        if (pending.Count == 0) return 0;

        var today = RaceLocalTime.Today(request.NowUtc);
        var events = (await schedule.ListRaceDayEventsAsync(today.AddDays(-2), today, cancellationToken))
            .ToDictionary(e => e.EventId);
        var total = 0;
        foreach (var group in pending.GroupBy(a => a.EventId))
        {
            IReadOnlyList<EventRaceRunner>? runners = null;
            foreach (var arrival in group)
            {
                try
                {
                    var bibs = Array.Empty<string>() as IReadOnlyCollection<string>;
                    if (events.TryGetValue(group.Key, out var raceEvent)
                        && raceEvent.Distances.FirstOrDefault(d => d.DistanceId == arrival.DistanceId) is { } distance
                        && distance.Checkpoints.FirstOrDefault(c => c.CheckpointId == arrival.CheckpointId) is { } checkpoint)
                    {
                        runners ??= await schedule.ListRaceRunnersAsync(group.Key, cancellationToken);
                        bibs = await SweepAsync(arrival, distance, checkpoint, runners, request.NowUtc, cancellationToken);
                        if (finisher is not null && string.Equals(checkpoint.Type, "Finish", StringComparison.OrdinalIgnoreCase))
                        {
                            await finisher.FinishAsync(group.Key, distance.DistanceId, cancellationToken);
                        }
                    }

                    // Event gone (suspended, cancelled) or checkpoint removed: close the arrival with nobody changed.
                    arrival.MarkDnfApplied(request.NowUtc, bibs);
                    await arrivals.SaveChangesAsync(cancellationToken);
                    total += bibs.Count;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Không áp dụng được DNF xe chốt đoàn {ArrivalId}.", arrival.Id);
                }
            }
        }

        return total;
    }

    private async Task<IReadOnlyCollection<string>> SweepAsync(
        StaffIncident arrival,
        EventCutoffDistance distance,
        EventCutoffCheckpoint checkpoint,
        IReadOnlyList<EventRaceRunner> runners,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        // A passage at this checkpoint or any later one means the runner is ahead of the broom.
        var aheadIds = distance.Checkpoints.Where(c => c.SortOrder >= checkpoint.SortOrder).Select(c => c.CheckpointId).ToArray();
        var ahead = (await scans.ListFirstPassagesByCheckpointsAsync(aheadIds, cancellationToken))
            .Select(p => p.RegistrationId)
            .ToHashSet();
        var behind = runners
            .Where(r => r.DistanceId == distance.DistanceId
                        && string.Equals(r.RaceStatus, "Running", StringComparison.OrdinalIgnoreCase)
                        && !ahead.Contains(r.RegistrationId))
            .Select(r => r.RegistrationId)
            .ToArray();
        if (behind.Length == 0) return [];

        var changed = await dnf.MarkDnfAsync(
            arrival.EventId, behind, BroomSweep.DnfReason(checkpoint.Name, arrival.OccurredAtUtc), arrival.UserId, nowUtc, cancellationToken);
        return changed
            .Select(c => c.BibNumber)
            .OrderBy(b => b.Length)
            .ThenBy(b => b, StringComparer.Ordinal)
            .ToArray();
    }
}
