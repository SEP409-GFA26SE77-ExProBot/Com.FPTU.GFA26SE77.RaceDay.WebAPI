using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.CheckpointScans;

public sealed class StartScanExistsQuery(RaceMonitoringDbContext db) : IStartScanExistsQuery
{
    public async Task<IReadOnlySet<Guid>> FindRegistrationsWithScansAsync(
        IReadOnlyCollection<Guid> registrationIds,
        IReadOnlyCollection<Guid> checkpointIds,
        CancellationToken cancellationToken = default)
    {
        if (registrationIds.Count == 0 || checkpointIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var registrations = registrationIds.Distinct().ToArray();
        var checkpoints = checkpointIds.Distinct().ToArray();
        var found = await db.CheckpointScans.AsNoTracking()
            .Where(scan => registrations.Contains(scan.RegistrationId) && checkpoints.Contains(scan.CheckpointId))
            .Select(scan => scan.RegistrationId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }
}
