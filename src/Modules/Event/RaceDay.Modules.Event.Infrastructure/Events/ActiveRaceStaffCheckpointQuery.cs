using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Map.Contracts.Courses;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class ActiveRaceStaffCheckpointQuery(
    EventDbContext db,
    IEventCoursesReadQuery courses) : IActiveRaceStaffCheckpointQuery
{
    public async Task<IReadOnlyList<ActiveRaceStaffCheckpoint>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return [];
        }

        var members = await db.StaffMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .ToListAsync(cancellationToken);
        var candidates = members
            .Select(member => new StaffCheckpointCandidate(
                member.Id,
                member.EventId,
                member.UserId,
                member.Role,
                member.Status,
                member.GetStations()))
            .ToList();
        var eventIds = candidates
            .Where(member => member.Role == EventStaffRole.RaceStaff && member.Status == EventStaffStatus.Active)
            .Select(member => member.EventId)
            .Distinct()
            .ToList();
        var courseMap = new Dictionary<StaffCourseKey, RaceCourseSnapshot>();
        foreach (var eventId in eventIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var snapshot in await courses.ListAsync(eventId, cancellationToken))
            {
                courseMap[new StaffCourseKey(snapshot.EventId, snapshot.DistanceId)] = snapshot;
            }
        }

        var rows = eventIds.Count == 0
            ? []
            : await (
                from checkpoint in db.Checkpoints.AsNoTracking()
                join distance in db.Distances.AsNoTracking() on checkpoint.DistanceId equals distance.Id
                where eventIds.Contains(distance.EventId)
                select new StaffCheckpointRow(
                    checkpoint.Id,
                    distance.EventId,
                    distance.Id,
                    checkpoint.ExternalId))
            .ToListAsync(cancellationToken);
        return ActiveRaceStaffCheckpointMatcher.Match(userId, candidates, courseMap, rows);
    }
}
