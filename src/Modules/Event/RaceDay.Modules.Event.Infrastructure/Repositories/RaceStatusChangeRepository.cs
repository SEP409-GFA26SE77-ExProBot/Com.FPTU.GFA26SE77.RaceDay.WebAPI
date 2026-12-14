using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class RaceStatusChangeRepository(EventDbContext db) : IRaceStatusChangeRepository
{
    public Task<RaceStatusChange?> GetLatestAsync(Guid registrationId, CancellationToken cancellationToken = default)
        => db.RaceStatusChanges.AsNoTracking().Where(x => x.RegistrationId == registrationId)
            .OrderByDescending(x => x.ChangedAtUtc).ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(RaceStatusChange change, CancellationToken cancellationToken = default)
        => await db.RaceStatusChanges.AddAsync(change, cancellationToken);

    public async Task<IReadOnlyList<RaceStatusChangeRow>> ListByEventAsync(Guid eventId, int take,
        CancellationToken cancellationToken = default)
    {
        var rows = await (
                from change in db.RaceStatusChanges.AsNoTracking()
                join reg in db.Registrations.AsNoTracking() on change.RegistrationId equals reg.Id
                where reg.EventId == eventId
                orderby change.ChangedAtUtc descending, change.Id descending
                select new { change, reg.BibNumber, reg.FullName })
            .Take(take)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];

        var actorIds = rows.Select(x => x.change.ChangedByUserId).Where(x => x != Guid.Empty).Distinct().ToList();
        var staffNames = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await (
                        from member in db.StaffMembers.AsNoTracking()
                        join profile in db.OrganizerStaffProfiles.AsNoTracking() on member.OrganizerStaffId equals profile.Id
                        where member.EventId == eventId && member.UserId != null && actorIds.Contains(member.UserId.Value)
                        select new { UserId = member.UserId!.Value, profile.FullName })
                    .ToListAsync(cancellationToken))
                .GroupBy(x => x.UserId)
                .ToDictionary(x => x.Key, x => x.First().FullName);

        return rows.Select(x => new RaceStatusChangeRow(x.change, x.BibNumber, x.FullName,
                staffNames.GetValueOrDefault(x.change.ChangedByUserId)))
            .ToList();
    }
}
