namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>Completes a runner using persisted checkpoint timestamps, never the upload time.</summary>
public interface IRegistrationChipFinishRecorder
{
    Task<bool> RecordAsync(
        Guid registrationId,
        Guid eventId,
        DateTime? startedAtUtc,
        DateTime finishedAtUtc,
        CancellationToken cancellationToken = default);
}
