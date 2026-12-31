namespace RaceDay.Modules.Event.Contracts.Simulation;

/// <summary>Server flag. When disabled the commit port writes nothing.</summary>
public interface ISimulationDemoGate
{
    bool Enabled { get; }

    /// <summary>OS time-zone id. Empty refuses the demo finish write.</summary>
    string? StartTimeZone { get; }
}

/// <summary>
/// Registration facts used by simulation preview and commit.
/// <see cref="GunStartedAtUtc"/> is the participation marker (gun time).
/// <see cref="StartChipAtUtc"/> is the first real start read. They are not the same column.
/// </summary>
public sealed record SimulationRegistrationState(
    Guid RegistrationId,
    Guid EventId,
    Guid DistanceId,
    string Bib,
    string FullName,
    string Status,
    string RaceStatus,
    DateTime? GunStartedAtUtc,
    DateTime? FinishedAtUtc,
    decimal? ResultSeconds,
    DateTime? StartChipAtUtc = null,
    bool HasRealStartScan = false,
    bool RequiresTicketClaim = false,
    DateTime? CheckedInAtUtc = null,
    DateTime? PresentAtUtc = null,
    DateTime? KitCollectedAtUtc = null)
{
    /// <summary>Individual: CheckedInAtUtc. Group ticket: PresentAtUtc. Kit collection is not attendance.</summary>
    public bool IsCheckedIn => RequiresTicketClaim ? PresentAtUtc is not null : CheckedInAtUtc is not null;
}

/// <summary>Displayed registration of one distance, including read-only official outcomes.</summary>
public sealed record SimulationParticipantState(
    Guid RegistrationId,
    Guid EventId,
    Guid DistanceId,
    string Bib,
    string FullName,
    string Status,
    string RaceStatus,
    DateTime? GunStartedAtUtc,
    DateTime? FinishedAtUtc,
    decimal? ResultSeconds,
    DateTime? StartChipAtUtc,
    bool HasRealStartScan,
    bool RequiresTicketClaim,
    DateTime? CheckedInAtUtc,
    DateTime? PresentAtUtc,
    DateTime? KitCollectedAtUtc,
    bool Eligible)
{
    public bool IsCheckedIn => RequiresTicketClaim ? PresentAtUtc is not null : CheckedInAtUtc is not null;
}

public sealed record SimulationAttendanceState(
    Guid RegistrationId,
    bool RequiresTicketClaim,
    DateTime? CheckedInAtUtc,
    DateTime? PresentAtUtc)
{
    public bool IsCheckedIn => RequiresTicketClaim ? PresentAtUtc is not null : CheckedInAtUtc is not null;
}

public interface ISimulationCandidateQuery
{
    Task<IReadOnlyList<SimulationRegistrationState>> ListEligibleAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Unfiltered read used to classify a commit. Null when the registration does not exist.</summary>
    Task<SimulationRegistrationState?> GetAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);

    /// <summary>Confirmed or Finished registrations with a BIB on this distance, including official results.</summary>
    Task<IReadOnlyList<SimulationParticipantState>> ListDisplayedAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<SimulationParticipantState>>([]);

    /// <summary>Batch attendance for the current roster. Throws if the store cannot be read.</summary>
    Task<IReadOnlyList<SimulationAttendanceState>> ListAttendanceAsync(
        IReadOnlyCollection<Guid> registrationIds,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<SimulationAttendanceState>>([]);
}

public sealed record OfficialStartClocks(
    DateOnly EventDate,
    TimeOnly? DistanceStartAt,
    TimeOnly? EventStartTime);

public interface ISimulationOfficialStartSource
{
    Task<OfficialStartClocks?> GetClocksAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default);
}

public static class SimulationCommitOutcomes
{
    public const string CommittedThisRun = "CommittedThisRun";
    public const string AlreadyRecordedElsewhere = "AlreadyRecordedElsewhere";
    public const string Skipped = "Skipped";
    public const string Retryable = "Retryable";
    public const string Unknown = "Unknown";
}

/// <summary>
/// Checkpoint split captured from the simulation session.
/// <see cref="ElapsedSeconds"/> remains for passage compatibility.
/// History persists <see cref="SimMicroseconds"/> and does not round-trip through double.
/// </summary>
public sealed record SimulationSplitDraft(
    string CheckpointExternalId,
    double ElapsedSeconds,
    long? SimMicroseconds = null,
    string? CheckpointName = null,
    string? CheckpointType = null,
    double? CheckpointKm = null,
    int? Sequence = null,
    Guid? EventCheckpointId = null);

/// <summary>Bib is the value captured on the simulation run, not a later registration bib.</summary>
public sealed record SimulationFinishDraft(
    Guid RegistrationId,
    double ElapsedSeconds,
    string Bib,
    IReadOnlyList<SimulationSplitDraft>? Splits = null,
    SimulationStatusDraft? Decision = null,
    string? RunnerName = null,
    long? FinishSimMicroseconds = null);

public sealed record SimulationStatusDraft(
    Guid RunId, string Status, string Reason, Guid ActorId, string CheckpointId, DateTime ChangedAtUtc,
    bool AutomaticCheckInDns = false);

/// <summary>Actor id is taken from the server user, never from this command.</summary>
/// <param name="StartedRegistrationIds">Runners who ran in this session, with or without a result (DNS excluded).</param>
public sealed record SimulationCommitCommand(
    Guid EventId,
    Guid DistanceId,
    IReadOnlyList<SimulationFinishDraft> Drafts,
    IReadOnlyCollection<Guid> AlreadyCommittedByThisRun,
    IReadOnlyCollection<Guid>? UnresolvedRegistrationIds = null,
    Guid RunId = default,
    int Seed = 0,
    double DistanceKm = 0,
    int ExpectedCheckpointCount = 0,
    IReadOnlyCollection<Guid>? StartedRegistrationIds = null);

public sealed record SimulationCommitItemResult(
    Guid RegistrationId,
    string Outcome,
    string? Reason,
    decimal? ResultSeconds);

public sealed record SimulationCommitBatch(
    bool Accepted,
    string? RefusalReason,
    IReadOnlyList<SimulationCommitItemResult> Items);

public interface ISimulationResultCommitPort
{
    Task<SimulationCommitBatch> CommitAsync(
        SimulationCommitCommand command,
        CancellationToken cancellationToken = default);
}
