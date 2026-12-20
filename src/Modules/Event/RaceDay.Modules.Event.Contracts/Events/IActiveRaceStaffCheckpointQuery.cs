namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>
/// One Active Race-staff member resolved to a single event checkpoint.
/// Event owns the station-to-checkpoint mapping. RaceMonitoring does not parse station ids.
/// </summary>
public sealed record ActiveRaceStaffCheckpoint(
    Guid MemberId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string ExternalId,
    string StationId);

public interface IActiveRaceStaffCheckpointQuery
{
    Task<IReadOnlyList<ActiveRaceStaffCheckpoint>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
