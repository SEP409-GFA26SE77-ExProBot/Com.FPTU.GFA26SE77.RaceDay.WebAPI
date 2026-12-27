using MediatR;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.Positioning.Contracts;
using RaceDay.Modules.Positioning.Domain;

namespace RaceDay.Modules.Positioning.Application;

public sealed record ListLiveStaffPositionsQuery(Guid EventId, Guid UserId, int? Offset) : IRequest<LiveStaffPositionPage?>;

public sealed class ListLiveStaffPositionsQueryHandler(
    PositioningAccess access,
    IEventPositioningAccessQuery staff,
    IPositionTracker tracker,
    IEventCoursesReadQuery courses,
    IStaffCheckInStore checkIns,
    TimeProvider clock) : IRequestHandler<ListLiveStaffPositionsQuery, LiveStaffPositionPage?>
{
    private const int PageSize = 100;
    internal static readonly TimeSpan LiveSampleAge = TimeSpan.FromSeconds(20);

    public async Task<LiveStaffPositionPage?> Handle(ListLiveStaffPositionsQuery request, CancellationToken cancellationToken)
    {
        if (!await access.CanWatchAsync(request.EventId, request.UserId, cancellationToken)) return null;

        // Only photographers and the broom wagon share GPS.
        var assignments = (await staff.ListActiveAsync(request.EventId, null, cancellationToken)).Where(PositioningAccess.SharesPosition);
        var people = assignments.GroupBy(assignment => assignment.UserId).OrderBy(group => group.Key);
        var window = request.Offset is { } offset ? people.Skip(offset).Take(PageSize + 1).ToArray() : people.ToArray();
        var now = clock.GetUtcNow();
        var liveCutoff = now - LiveSampleAge;
        IReadOnlyList<RaceCourseSnapshot>? routes = null;
        var positions = new List<LiveStaffPosition>();
        foreach (var batch in (request.Offset.HasValue ? window.Take(PageSize) : window).Chunk(PageSize))
        {
            var samples = await Task.WhenAll(batch.Select(async person =>
            {
                var checkedIn = await checkIns.GetAsync(request.EventId, person.Key, cancellationToken) is not null;
                // A sample from a finished check-in session is not a current position.
                var sample = checkedIn
                    ? await tracker.GetLatestAsync(request.EventId, person.Key, cancellationToken)
                    : null;
                return (Person: person, Sample: sample);
            }));

            foreach (var (person, sample) in samples)
            {
                var assigned = person.ToArray();
                if (sample is null)
                {
                    positions.Add(ToPosition(person.Key, assigned, sample: null, PhotographerZone.MissingGps, PhotographerZone.Unavailable));
                    continue;
                }

                var gpsStatus = sample.CapturedAtUtc < liveCutoff ? PhotographerZone.StaleGps : PhotographerZone.LiveGps;
                string zoneStatus;
                if (gpsStatus == PhotographerZone.StaleGps)
                {
                    zoneStatus = PhotographerZone.Unavailable;
                }
                else
                {
                    routes ??= await courses.ListAsync(request.EventId, cancellationToken);
                    zoneStatus = PhotographerZone.Evaluate(
                        assigned, sample.Point, sample.AccuracyMeters, routes);
                }

                positions.Add(ToPosition(person.Key, assigned, sample, gpsStatus, zoneStatus));
            }
        }

        return new LiveStaffPositionPage(positions, window.Length > PageSize ? request.Offset + PageSize : null);
    }

    internal static LiveStaffPosition ToPosition(
        Guid userId,
        IEnumerable<PositioningStaffAssignment> assignments,
        PositionSample sample)
        => ToPosition(userId, assignments, sample, PhotographerZone.LiveGps, PhotographerZone.Unavailable);

    internal static LiveStaffPosition ToPosition(
        Guid userId,
        IEnumerable<PositioningStaffAssignment> assignments,
        PositionSample? sample,
        string gpsStatus,
        string zoneStatus)
    {
        var list = assignments as IReadOnlyList<PositioningStaffAssignment> ?? assignments.ToArray();
        var roles = list.Select(assignment => assignment.Role).Distinct().Order().ToArray();
        var stations = list.SelectMany(assignment => assignment.Stations)
            .GroupBy(station => station.Id)
            .Select(station => new LiveStaffStation(station.Key, station.Select(item => item.Label).FirstOrDefault(label => !string.IsNullOrWhiteSpace(label))))
            .ToArray();
        return new LiveStaffPosition(
            userId,
            list.First().Name,
            roles,
            stations,
            sample?.Point.Latitude,
            sample?.Point.Longitude,
            sample?.CapturedAtUtc,
            zoneStatus,
            gpsStatus);
    }
}
