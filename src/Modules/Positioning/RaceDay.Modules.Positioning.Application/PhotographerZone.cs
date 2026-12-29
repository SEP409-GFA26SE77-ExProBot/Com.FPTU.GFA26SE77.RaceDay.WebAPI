using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.Positioning.Domain;

namespace RaceDay.Modules.Positioning.Application;

/// <summary>
/// Same zone rule as POST /positions: nearest photographer station, checkpoint 500 m, course 100 m,
/// uncertain when GPS accuracy covers the zone edge. Does not invent new radii.
/// </summary>
public static class PhotographerZone
{
    public const string Unavailable = "unavailable";
    public const string MissingGps = "missing";
    public const string StaleGps = "stale";
    public const string LiveGps = "live";

    public static string Evaluate(
        IReadOnlyList<PositioningStaffAssignment> assignments,
        GeoPoint point,
        double accuracyMeters,
        IReadOnlyList<RaceCourseSnapshot> routes)
    {
        var zoned = assignments.Where(PositioningAccess.HasZoneAlerts).ToArray();
        if (zoned.Length == 0 && assignments.Any(PositioningAccess.SharesPosition))
        {
            return PositionReceiptNotZoneChecked;
        }

        var nearestEdge = double.PositiveInfinity;
        var configured = false;
        foreach (var assignment in zoned)
        {
            foreach (var station in assignment.Stations)
            {
                if (!HasGeometry(station.Id))
                {
                    continue;
                }

                configured = true;
                var distance = DistanceFromZone(point, station.Id, routes);
                if (distance < nearestEdge)
                {
                    nearestEdge = distance;
                }
            }
        }

        if (!configured)
        {
            return "unconfigured";
        }

        bool? outside = accuracyMeters > 0 && Math.Abs(nearestEdge) <= accuracyMeters
            ? null
            : nearestEdge > 0;
        return outside switch
        {
            true => "outside",
            false => "inside",
            null => "uncertain"
        };
    }

    public const string PositionReceiptNotZoneChecked = "not-zone-checked";

    public static bool HasGeometry(string stationId)
        => stationId == "duty:float" || stationId.StartsWith("map:", StringComparison.Ordinal);

    public static double DistanceFromZone(GeoPoint position, string stationId, IReadOnlyList<RaceCourseSnapshot> routes)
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
