namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>
/// Cross-module read for cut-off monitoring. Event owns checkpoints, cut-off strings and registrations;
/// RaceMonitoring only reads them through this contract.
/// </summary>
public interface IEventCutoffScheduleQuery
{
    /// <summary>
    /// Events whose race day, or the start day of one of their distances, falls in [fromDate, toDate] and that are not draft,
    /// rejected, cancelled or suspended.
    /// </summary>
    Task<IReadOnlyList<EventCutoffSchedule>> ListRaceDayEventsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default);

    /// <summary>Confirmed registrations with a BIB on one event, including the race status kept by Event.</summary>
    Task<IReadOnlyList<EventRaceRunner>> ListRaceRunnersAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    /// <summary>Order of a checkpoint on its distance (0 = first). Null when the checkpoint does not exist.</summary>
    Task<int?> GetCheckpointSortOrderAsync(
        Guid checkpointId,
        CancellationToken cancellationToken = default);
}

/// <param name="EventStartTime">Event start (Vietnam wall-clock); distances without their own StartAt start then.</param>
public sealed record EventCutoffSchedule(
    Guid EventId,
    string EventName,
    DateOnly EventDate,
    IReadOnlyList<EventCutoffDistance> Distances,
    TimeOnly? EventStartTime = null);

/// <param name="StartDate">Own start day (Vietnam); null = the distance starts on the event day.</param>
public sealed record EventCutoffDistance(
    Guid DistanceId,
    string Name,
    TimeOnly? StartAt,
    IReadOnlyList<EventCutoffCheckpoint> Checkpoints,
    DateOnly? StartDate = null);

/// <summary>Cutoff is the raw organizer value, usually "HH:mm" local time on race day.</summary>
/// <param name="ExternalId">Map course checkpoint id (what GPS matching uses); null for checkpoints not drawn on the map.</param>
public sealed record EventCutoffCheckpoint(
    Guid CheckpointId,
    string Name,
    double Km,
    int SortOrder,
    string Type,
    string? Cutoff,
    string? ExternalId = null);

public sealed record EventRaceRunner(
    Guid RegistrationId,
    Guid DistanceId,
    string BibNumber,
    string RunnerName,
    string RaceStatus,
    DateTime? StartedAtUtc);

/// <summary>
/// Event-side write for the broom wagon sweep: sets runners still on course to DNF with a server reason and an audit
/// row in race_status_changes. Only registrations of <c>eventId</c> that are Confirmed, Running and not finished change;
/// others are skipped silently (already DNF, finished, …).
/// </summary>
public interface IBroomDnfWriter
{
    Task<IReadOnlyList<BroomDnfResult>> MarkDnfAsync(
        Guid eventId,
        IReadOnlyCollection<Guid> registrationIds,
        string reason,
        Guid actorUserId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Event-side end of a distance: the broom wagon reached the finish, so nobody is on course any more. Confirmed runners left
/// without a result become DNF (started) or DNS (never started). The event becomes Completed once every distance with
/// runners has ended. Safe to call again.
/// </summary>
public interface IDistanceFinisher
{
    Task FinishAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default);
}

public sealed record BroomDnfResult(Guid RegistrationId, string BibNumber);
