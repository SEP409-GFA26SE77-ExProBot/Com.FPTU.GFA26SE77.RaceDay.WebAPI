using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Finance;

public sealed class OrganizerRegistrationScopeQuery(EventDbContext db) : IOrganizerRegistrationScopeQuery
{
    public async Task<IReadOnlyList<Guid>> ListIdsAsync(Guid organizerId, Guid? eventId, CancellationToken ct)
        => await (from r in db.Registrations.AsNoTracking()
                  join e in db.RaceEvents on r.EventId equals e.Id
                  where e.OrganizerUserId == organizerId && (!eventId.HasValue || e.Id == eventId.Value)
                  select r.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<OrganizerRegistrationInfo>> ReadDetailsAsync(Guid organizerId,
        IReadOnlyList<Guid> registrationIds, CancellationToken ct)
    {
        var ids = registrationIds.ToArray();
        return await (from r in db.Registrations.AsNoTracking()
                      join e in db.RaceEvents on r.EventId equals e.Id
                      join d in db.Distances on r.DistanceId equals d.Id
                      where e.OrganizerUserId == organizerId && ids.Contains(r.Id)
                      select new OrganizerRegistrationInfo(r.Id, e.Id, e.Name, d.Name, r.FullName, r.Email))
            .ToListAsync(ct);
    }
}
