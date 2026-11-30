namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>
/// Writes a runner's chip start (crossing at a Start-type checkpoint) on the registration, so every result is
/// chip time: finish − own start. Called by RaceMonitoring after a checkpoint scan is saved.
/// </summary>
public interface IRegistrationChipStartRecorder
{
    /// <returns>True when the stored chip start changed.</returns>
    Task<bool> RecordAsync(
        Guid registrationId,
        Guid eventId,
        DateTime crossedAtUtc,
        CancellationToken cancellationToken = default);
}
