using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.Positioning.Contracts;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Modules.Positioning.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Positioning.Application;

public sealed record PositionSample(GeoPoint Point, double AccuracyMeters, DateTimeOffset CapturedAtUtc);
/// <param name="BecameInside">Inside now while the last known state was outside or unknown (first sample, or the
/// state expired). An open out-of-zone row, if any, is closed then.</param>
public sealed record PositionRecordResult(bool Accepted, bool BecameOutside, bool BecameInside = false);

public interface IPositionTracker
{
    Task<PositionRecordResult> RecordAsync(Guid eventId, Guid userId, PositionSample sample, bool? isOutside, CancellationToken ct);
    Task<PositionSample?> GetLatestAsync(Guid eventId, Guid userId, CancellationToken ct);
    /// <summary>Drops the live sample so a checked-out session cannot be shown or reused after the next check-in.</summary>
    Task ClearAsync(Guid eventId, Guid userId, CancellationToken ct);
}

public interface IPositionEventPublisher
{
    void Publish(PositionAlert alert);
    void Publish(Guid eventId, LiveStaffPosition position);
}

public sealed record ReportPositionCommand(Guid EventId, Guid UserId, ReportPositionBody Body) : IRequest<PositionReceipt?>;

public sealed class ReportPositionCommandHandler(
    PositioningAccess access,
    IEventCoursesReadQuery courses,
    IPositionTracker tracker,
    IPositionEventPublisher events,
    IStaffCheckInStore checkIns,
    IStaffIncidentSink incidents,
    IBroomWagonArrivalSink brooms,
    ILogger<ReportPositionCommandHandler> logger,
    TimeProvider clock) : IRequestHandler<ReportPositionCommand, PositionReceipt?>
{
    public const string BroomStationId = "duty:broom";

    /// <summary>
    /// Broom wagon "reached" a checkpoint within this distance (and with GPS at least this accurate). Much tighter than
    /// the 500 m staff zone: runners just ahead of the broom must not be counted as behind it.
    /// </summary>
    public const double BroomArrivalRadiusMeters = 50;

    public async Task<PositionReceipt?> Handle(ReportPositionCommand request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var body = request.Body;
        if (body is not { Latitude: double lat, Longitude: double lng, AccuracyMeters: double accuracy, CapturedAtUtc: { } capturedAt }
            || !new GeoPoint(lat, lng).IsValid || !double.IsFinite(accuracy) || accuracy < 0
            || capturedAt < now.AddMinutes(-2) || capturedAt > now.AddSeconds(15))
        {
            throw new DomainException("Tọa độ, độ chính xác hoặc thời điểm GPS không hợp lệ.");
        }

        var reporting = await access.GetReportingAccessAsync(request.EventId, request.UserId, cancellationToken);
        if (reporting is null) return null;
        // Race-staff at checkpoints no longer send GPS: only photographers and the broom wagon do.
        var assignments = reporting.Assignments.Where(PositioningAccess.SharesPosition).ToArray();
        if (assignments.Length == 0 && !reporting.IsOrganizer) return null;
        if (!reporting.IsOrganizer && await checkIns.GetAsync(request.EventId, request.UserId, cancellationToken) is null)
        {
            return PositionReceipt.NotCheckedIn;
        }

        var point = new GeoPoint(lat, lng);
        var nearestEdge = double.PositiveInfinity;
        PositioningStaffAssignment? nearestAssignment = null;
        IReadOnlyList<RaceCourseSnapshot>? routes = null;
        // Out-of-zone alerts are for photographers only; race-staff positions are still shared but not zone-checked.
        var zoned = assignments.Where(PositioningAccess.HasZoneAlerts).ToArray();
        if (zoned.Any(assignment => assignment.Stations.Any(station => HasGeometry(station.Id))))
        {
            routes = await courses.ListAsync(request.EventId, cancellationToken);
            foreach (var assignment in zoned)
            {
                foreach (var station in assignment.Stations)
                {
                    var distance = DistanceFromZone(point, station.Id, routes);
                    if (distance >= nearestEdge) continue;
                    nearestEdge = distance;
                    nearestAssignment = assignment;
                }
            }
        }

        bool? outside = nearestAssignment is null || accuracy > 0 && Math.Abs(nearestEdge) <= accuracy
            ? null
            : nearestEdge > 0;

        var alertZone = reporting.AlertsStartAt is { } alertsStartAt && now >= alertsStartAt
            ? outside
            : null;
        var sample = new PositionSample(point, accuracy, capturedAt);
        var recorded = await tracker.RecordAsync(request.EventId, request.UserId, sample, alertZone, cancellationToken);
        if (!reporting.IsOrganizer
            && await checkIns.GetAsync(request.EventId, request.UserId, cancellationToken) is null)
        {
            // Check-out won the race: do not leave this sample live or publish it.
            await tracker.ClearAsync(request.EventId, request.UserId, cancellationToken);
            return PositionReceipt.NotCheckedIn;
        }

        var zoneStatus = zoned.Length == 0 && assignments.Length > 0 ? PositionReceipt.NotZoneChecked
            : nearestAssignment is null ? "unconfigured" : outside switch
            {
                true => "outside",
                false => "inside",
                null => "uncertain"
            };
        if (recorded.Accepted && assignments.Length > 0 && capturedAt >= now - ListLiveStaffPositionsQueryHandler.LiveSampleAge)
        {
            events.Publish(request.EventId, ListLiveStaffPositionsQueryHandler.ToPosition(
                request.UserId, assignments, sample, PhotographerZone.LiveGps, zoneStatus));
            if (!reporting.IsOrganizer
                && await checkIns.GetAsync(request.EventId, request.UserId, cancellationToken) is null)
            {
                await tracker.ClearAsync(request.EventId, request.UserId, cancellationToken);
                events.Publish(request.EventId, ListLiveStaffPositionsQueryHandler.ToPosition(
                    request.UserId, assignments, sample: null, PhotographerZone.MissingGps, PhotographerZone.Unavailable));
                return PositionReceipt.NotCheckedIn;
            }
        }
        if (recorded.BecameOutside && nearestAssignment is not null)
        {
            events.Publish(new PositionAlert(request.EventId, request.UserId, nearestAssignment.Id, nearestAssignment.Name, nearestAssignment.Role, now));
            var staffMember = new StaffIncidentStaff(request.EventId, request.UserId, nearestAssignment.Name,
                nearestAssignment.Role, StaffZones.Describe([nearestAssignment]));
            await RecordIncidentAsync(ct => incidents.RecordLeftZoneAsync(
                staffMember, new StaffIncidentPoint(lat, lng, accuracy), capturedAt, ct), cancellationToken);
        }
        else if (recorded.BecameInside)
        {
            await RecordIncidentAsync(ct => incidents.RecordReturnedAsync(
                request.EventId, request.UserId, capturedAt, ct), cancellationToken);
        }

        string? broomCheckpoint = null;
        var broom = assignments.FirstOrDefault(a => a.Stations.Any(station => station.Id == BroomStationId));
        if (broom is not null && recorded.Accepted && accuracy <= BroomArrivalRadiusMeters
            && reporting.AlertsStartAt is { } broomOpensAt && now >= broomOpensAt)
        {
            routes ??= await courses.ListAsync(request.EventId, cancellationToken);
            var staffMember = new StaffIncidentStaff(request.EventId, request.UserId, broom.Name, broom.Role, StaffZones.Describe([broom]));
            foreach (var (route, checkpoint) in NearbyCheckpoints(point, routes))
            {
                var label = await RecordBroomAsync(new BroomCheckpointProximity(
                    staffMember, route.DistanceId, checkpoint.Id, new StaffIncidentPoint(lat, lng, accuracy), capturedAt), cancellationToken);
                broomCheckpoint ??= label;
            }
        }

        return new PositionReceipt(zoneStatus, broomCheckpoint);
    }

    /// <summary>Course checkpoints (not the start) within <see cref="BroomArrivalRadiusMeters"/>, on every distance.</summary>
    private static IEnumerable<(RaceCourseSnapshot Route, RaceCourseCheckpoint Checkpoint)> NearbyCheckpoints(
        GeoPoint position, IReadOnlyList<RaceCourseSnapshot> routes)
        => routes.SelectMany(route => route.Checkpoints
            .Where(checkpoint => !string.Equals(checkpoint.Type, "start", StringComparison.OrdinalIgnoreCase)
                && new GeoPoint(checkpoint.Lat, checkpoint.Lng).IsValid
                && ActivityArea.DistanceToCheckpoint(position, new GeoPoint(checkpoint.Lat, checkpoint.Lng)) <= BroomArrivalRadiusMeters)
            .Select(checkpoint => (route, checkpoint)));

    /// <summary>Like the incident log, the broom sweep is secondary to the GPS report.</summary>
    private async Task<string?> RecordBroomAsync(BroomCheckpointProximity proximity, CancellationToken cancellationToken)
    {
        try
        {
            return await brooms.RecordProximityAsync(proximity, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not record a broom wagon checkpoint arrival.");
            return null;
        }
    }

    /// <summary>The incident log is secondary: a database error must not make the GPS report fail.</summary>
    private async Task RecordIncidentAsync(Func<CancellationToken, Task> record, CancellationToken cancellationToken)
    {
        try
        {
            await record(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not record a staff zone change.");
        }
    }

    private static bool HasGeometry(string stationId) => stationId == "duty:float" || stationId.StartsWith("map:", StringComparison.Ordinal);

    private static double DistanceFromZone(GeoPoint position, string stationId, IReadOnlyList<RaceCourseSnapshot> routes)
    {
        if (stationId == "duty:float")
        {
            return routes.Select(route => ActivityArea.DistanceToCourse(position,
                    route.Polyline.Select(point => new GeoPoint(point.Lat, point.Lng)).ToArray()))
                .DefaultIfEmpty(double.PositiveInfinity).Min() - ActivityArea.CourseRadiusMeters;
        }

        var parts = stationId.Split(':', 3);
        if (parts.Length != 3 || parts[0] != "map" || !Guid.TryParse(parts[1], out var distanceId))
        {
            return double.PositiveInfinity;
        }

        var checkpoint = routes.FirstOrDefault(route => route.DistanceId == distanceId)?
            .Checkpoints.FirstOrDefault(checkpoint => checkpoint.Id == parts[2]);
        if (checkpoint is null) return double.PositiveInfinity;
        var center = new GeoPoint(checkpoint.Lat, checkpoint.Lng);
        return center.IsValid
            ? ActivityArea.DistanceToCheckpoint(position, center) - ActivityArea.CheckpointRadiusMeters
            : double.PositiveInfinity;
    }
}
