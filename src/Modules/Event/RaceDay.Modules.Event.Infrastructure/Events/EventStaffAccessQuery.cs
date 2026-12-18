using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class EventStaffAccessQuery(EventDbContext db) : IEventStaffAccessQuery, IEventPositioningAccessQuery
{
    public async Task<IReadOnlyList<PositioningStaffAssignment>> ListActiveAsync(
        Guid eventId, Guid? userId, CancellationToken cancellationToken = default)
    {
        var rows = await (
                from member in db.StaffMembers.AsNoTracking()
                join profile in db.OrganizerStaffProfiles.AsNoTracking() on member.OrganizerStaffId equals profile.Id
                where member.EventId == eventId && member.UserId.HasValue
                      && (userId == null || member.UserId == userId) && member.Status == EventStaffStatus.Active
                select new { member, profile.FullName })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new PositioningStaffAssignment(
            row.member.Id,
            row.member.UserId!.Value,
            row.FullName,
            row.member.Role == EventStaffRole.Photographer ? "photographer" : "race-staff",
            row.member.GetStations().Select(station => new PositioningStaffStation(station.StationId, station.StationLabel)).ToArray())).ToArray();
    }

    public Task<bool> IsActivePhotographerAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => db.StaffMembers.AsNoTracking().AnyAsync(
            x => x.EventId == eventId
                 && x.UserId == userId
                 && x.Role == EventStaffRole.Photographer
                 && x.Status == EventStaffStatus.Active,
            cancellationToken);

    public Task<bool> ExistsActiveStaffUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => db.StaffMembers.AsNoTracking().AnyAsync(
            x => x.EventId == eventId
                 && x.UserId == userId
                 && x.Status == EventStaffStatus.Active,
            cancellationToken);
}
