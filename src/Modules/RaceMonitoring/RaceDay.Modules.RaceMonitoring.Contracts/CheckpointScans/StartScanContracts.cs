namespace RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;

/// <summary>
/// Which registrations already have a persisted checkpoint scan at one of the given checkpoints.
/// Callers pass start-checkpoint ids when they need a real start read.
/// Only <c>checkpoint_scans</c> rows count. Simulation timeline logs are not scans.
/// Rejected and invalid attempts are not stored, so they are not returned.
/// </summary>
public interface IStartScanExistsQuery
{
    Task<IReadOnlySet<Guid>> FindRegistrationsWithScansAsync(
        IReadOnlyCollection<Guid> registrationIds,
        IReadOnlyCollection<Guid> checkpointIds,
        CancellationToken cancellationToken = default);
}
