using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;

namespace RaceDay.Modules.Event.Application.Staff;

public readonly record struct StaffCourseKey(Guid EventId, Guid DistanceId);

/// <summary>Membership already loaded. Stations come from <see cref="EventStaffMember.GetStations"/>.</summary>
public sealed record StaffCheckpointCandidate(
    Guid MemberId,
    Guid EventId,
    Guid? UserId,
    EventStaffRole Role,
    EventStaffStatus Status,
    IReadOnlyList<StaffStationAssignment> Stations);

/// <summary>Event checkpoint row. Type is intentionally absent: map cp is stored as Aid.</summary>
public sealed record StaffCheckpointRow(
    Guid CheckpointId,
    Guid EventId,
    Guid DistanceId,
    string? ExternalId);

/// <summary>
/// Resolves Active Race-staff map stations to event checkpoint ids.
/// A course point counts only when its type is start, cp or finish.
/// ExternalId matches the map checkpoint id with ordinal comparison after trim.
/// </summary>
public static class ActiveRaceStaffCheckpointMatcher
{
    public static IReadOnlyList<ActiveRaceStaffCheckpoint> Match(
        Guid userId,
        IReadOnlyList<StaffCheckpointCandidate> members,
        IReadOnlyDictionary<StaffCourseKey, RaceCourseSnapshot> courses,
        IReadOnlyList<StaffCheckpointRow> checkpoints)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(courses);
        ArgumentNullException.ThrowIfNull(checkpoints);
        if (userId == Guid.Empty)
        {
            return [];
        }

        var results = new List<ActiveRaceStaffCheckpoint>();
        var eligible = members.Where(member =>
            member.UserId == userId
            && member.Role == EventStaffRole.RaceStaff
            && member.Status == EventStaffStatus.Active);
        foreach (var group in eligible.GroupBy(member => member.EventId))
        {
            if (TryResolveEvent(group.ToList(), courses, checkpoints, out var grant))
            {
                results.Add(grant);
            }
        }

        return results
            .OrderBy(grant => grant.EventId)
            .ToArray();
    }

    private static bool TryResolveEvent(
        IReadOnlyList<StaffCheckpointCandidate> members,
        IReadOnlyDictionary<StaffCourseKey, RaceCourseSnapshot> courses,
        IReadOnlyList<StaffCheckpointRow> checkpoints,
        out ActiveRaceStaffCheckpoint grant)
    {
        grant = null!;
        var resolved = new List<ActiveRaceStaffCheckpoint>();
        foreach (var member in members)
        {
            if (!TryResolveMember(member, courses, checkpoints, out var one))
            {
                return false;
            }

            resolved.Add(one);
        }

        if (resolved.Count == 0
            || resolved.Select(item => item.CheckpointId).Distinct().Count() != 1
            || resolved.Select(item => item.DistanceId).Distinct().Count() != 1
            || resolved.Select(item => item.StationId).Distinct(StringComparer.Ordinal).Count() != 1)
        {
            return false;
        }

        grant = resolved.OrderBy(item => item.MemberId).First();
        return true;
    }

    private static bool TryResolveMember(
        StaffCheckpointCandidate member,
        IReadOnlyDictionary<StaffCourseKey, RaceCourseSnapshot> courses,
        IReadOnlyList<StaffCheckpointRow> checkpoints,
        out ActiveRaceStaffCheckpoint grant)
    {
        grant = null!;
        if (member.Stations.Count != 1
            || !TryParseMap(member.Stations[0].StationId, out var distanceId, out var courseCheckpointId))
        {
            return false;
        }

        if (!courses.TryGetValue(new StaffCourseKey(member.EventId, distanceId), out var course)
            || course.EventId != member.EventId
            || course.DistanceId != distanceId)
        {
            return false;
        }

        var points = course.Checkpoints
            .Where(point => string.Equals(point.Id?.Trim(), courseCheckpointId, StringComparison.Ordinal))
            .ToList();
        if (points.Count != 1)
        {
            return false;
        }

        var type = points[0].Type?.Trim().ToLowerInvariant();
        if (type is not ("start" or "cp" or "finish"))
        {
            return false;
        }

        var rows = checkpoints
            .Where(row => row.EventId == member.EventId
                && row.DistanceId == distanceId
                && string.Equals(row.ExternalId?.Trim(), courseCheckpointId, StringComparison.Ordinal))
            .ToList();
        if (rows.Count != 1 || rows[0].CheckpointId == Guid.Empty)
        {
            return false;
        }

        grant = new ActiveRaceStaffCheckpoint(
            member.MemberId,
            member.EventId,
            distanceId,
            rows[0].CheckpointId,
            rows[0].ExternalId!.Trim(),
            member.Stations[0].StationId.Trim());
        return true;
    }

    private static bool TryParseMap(string? stationId, out Guid distanceId, out string courseCheckpointId)
    {
        distanceId = Guid.Empty;
        courseCheckpointId = "";
        if (string.IsNullOrWhiteSpace(stationId))
        {
            return false;
        }

        var parts = stationId.Trim().Split(':', 3);
        if (parts.Length != 3
            || !string.Equals(parts[0], "map", StringComparison.Ordinal)
            || !Guid.TryParse(parts[1], out distanceId)
            || string.IsNullOrWhiteSpace(parts[2]))
        {
            return false;
        }

        courseCheckpointId = parts[2].Trim();
        return distanceId != Guid.Empty && courseCheckpointId.Length > 0;
    }
}
