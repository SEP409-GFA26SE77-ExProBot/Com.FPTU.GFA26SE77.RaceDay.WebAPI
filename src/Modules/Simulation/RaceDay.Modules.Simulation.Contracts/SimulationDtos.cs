namespace RaceDay.Modules.Simulation.Contracts;

public sealed record SimulationPointDto(double Lat, double Lng);

public sealed record SimulationCheckpointDto(
    string Id,
    string Name,
    double Km,
    double Lat,
    double Lng,
    string Type);

public sealed record SimulationPreviewDto(
    Guid EventId,
    Guid DistanceId,
    string Title,
    double DistanceKm,
    int EligibleCount,
    bool CourseReady,
    string? CourseError,
    IReadOnlyList<SimulationPointDto> Polyline,
    IReadOnlyList<SimulationCheckpointDto> Checkpoints,
    Guid? ActiveRunId,
    string Mode = "Standard",
    int TotalParticipants = 0,
    int CheckedInCount = 0,
    int NotCheckedInCount = 0,
    int EligibleRunnerCount = 0,
    int ExcludedCount = 0,
    int AutomaticDnsCount = 0);

public sealed record SimulationSplitDto(
    string CheckpointId,
    string Name,
    double Km,
    double SimSeconds);

public sealed record SimulationAthleteDto(
    Guid RegistrationId,
    string Bib,
    string FullName,
    string ChipId,
    double BaseKmh,
    double SpeedKmh,
    double CourseKm,
    string Motion,
    bool Sos,
    bool ValidFinish,
    decimal? ResultSeconds,
    double? FinishSimSeconds,
    IReadOnlyList<SimulationSplitDto> Splits,
    double ProgressPercentage = 0,
    double RemainingKm = 0,
    double? PaceMinutesPerKm = null,
    int PassedCheckpointCount = 0,
    int TotalCheckpointCount = 0,
    string? LastCheckpointId = null,
    string? NextCheckpointId = null,
    bool IsCheckedIn = false,
    bool SimulationEligible = true,
    string? ExclusionReason = null,
    bool AutomaticDns = false,
    string? SimulationStatus = null);

public sealed record SimulationRankDto(
    int Rank,
    Guid RegistrationId,
    string Bib,
    string FullName,
    decimal ResultSeconds,
    double FinishSimSeconds);

public sealed record SimulationCheckpointLeaderDto(
    string CheckpointId,
    Guid RegistrationId,
    string Bib,
    double SimSeconds);

public sealed record SimulationLogDto(
    long Sequence,
    double SimSeconds,
    string Kind,
    string Subject);

/// <summary>
/// Full state of one in-memory demo run. <see cref="Version"/> increases by 1 on each change.
/// <see cref="Generation"/> increases when Reset or New Run replaces the run; <see cref="Version"/> then restarts at 1.
/// </summary>
public sealed record SimulationSnapshotDto(
    Guid RunId,
    int Generation,
    long Version,
    Guid EventId,
    Guid DistanceId,
    string Phase,
    string CommitState,
    int Seed,
    double PlaybackRate,
    double SimulatedSeconds,
    double DistanceKm,
    string Title,
    bool DiscardRequired,
    IReadOnlyList<Guid> CommittedRegistrationIds,
    IReadOnlyList<SimulationPointDto> Polyline,
    IReadOnlyList<SimulationCheckpointDto> Checkpoints,
    IReadOnlyList<SimulationAthleteDto> Athletes,
    IReadOnlyList<SimulationRankDto> Ranking,
    IReadOnlyList<SimulationCheckpointLeaderDto> CheckpointLeaders,
    IReadOnlyList<SimulationLogDto> Log,
    IReadOnlyList<SimulationDecisionDto>? Decisions = null, bool DecisionsEditable = true,
    bool AutoDnsProtectionActive = false,
    DateTime? AutoDnsProtectionExpiresAtUtc = null,
    bool AutoDnsProtectionExpired = false,
    string Mode = "Standard",
    int TotalParticipants = 0,
    int CheckedInCount = 0,
    int NotCheckedInCount = 0,
    int EligibleRunnerCount = 0,
    int ExcludedCount = 0,
    int AutomaticDnsCount = 0);

/// <summary>Paginated roster row. Read-only participants are listed here, not on every SignalR snapshot.</summary>
public sealed record SimulationParticipantDto(
    Guid RegistrationId,
    string Bib,
    string Name,
    bool IsCheckedIn,
    bool SimulationEligible,
    string? ExclusionReason,
    bool AutomaticDns,
    string SimulationStatus,
    bool ReadOnly);

public sealed record SimulationParticipantPageDto(
    Guid RunId,
    string Mode,
    int Page,
    int PageSize,
    int Total,
    int TotalParticipants,
    int CheckedInCount,
    int NotCheckedInCount,
    int EligibleRunnerCount,
    int ExcludedCount,
    int AutomaticDnsCount,
    IReadOnlyList<SimulationParticipantDto> Items);

public sealed record SimulationDecisionDto(
    Guid Id, Guid RegistrationId, string Bib, string PreviousStatus, string Status,
    string Reason, string? Evidence, Guid ActorId, string CheckpointId, DateTime CreatedAtUtc,
    string Resolution, Guid? ReviewedBy = null, DateTime? ReviewedAtUtc = null, string? ReviewReason = null,
    double? CreatedAtSimSeconds = null, double? ReviewedAtSimSeconds = null,
    string? ActorName = null, string? ReviewedByName = null);

public sealed record StaffCheckpointAthleteDto(
    Guid RegistrationId, string Bib, string FullName, string Motion, bool Sos,
    double CourseKm, double SpeedKmh, double? PassedAtSeconds, double RemainingKm,
    bool CanDnf, bool CanDns, bool CanReport, bool IsInAssignedSegment = false,
    SimulationDecisionDto? PendingDq = null, bool HasPendingDq = false);

public sealed record StaffCheckpointSnapshotDto(
    Guid EventId, string EventName, Guid DistanceId, string Title,
    SimulationCheckpointDto Checkpoint, IReadOnlyList<SimulationPointDto> Polyline, double DistanceKm,
    Guid? RunId, int Generation, long Version, string? Phase, double SimulatedSeconds,
    double PlaybackRate, string? CommitState,
    IReadOnlyList<StaffCheckpointAthleteDto> Athletes, IReadOnlyList<SimulationDecisionDto> Decisions,
    double SegmentFromKm = 0, double? SegmentToKm = null, long HistoryVersion = 0,
    bool CanSubmitExport = false, string? ExportBlockedReason = null,
    DateTime? SubmittedAtUtc = null, Guid? SubmittedBy = null, string? SubmittedByName = null);

public sealed record SimulationCommitItemDto(
    Guid RegistrationId,
    string Outcome,
    string? Reason,
    decimal? ResultSeconds);

public sealed record SimulationCommitResponseDto(
    bool Accepted,
    string? RefusalReason,
    IReadOnlyList<SimulationCommitItemDto> Items,
    SimulationSnapshotDto Snapshot);

/// <summary>Sent on the previous hub group when Reset or New Run replaces the run.</summary>
public sealed record SimulationRunReplacedDto(
    Guid PreviousRunId,
    int PreviousGeneration,
    Guid RunId,
    int Generation,
    long Version);

/// <summary>Sent on the run hub group when the organizer ends the session. No replacement run is created.</summary>
public sealed record SimulationRunEndedDto(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    DateTime EndedAtUtc,
    string Reason);

public sealed record EndSimulationRunRequest(bool ConfirmDiscard = false);

/// <summary>
/// End Session result. <see cref="RequiresConfirmation"/> is true when the RAM draft is still held.
/// </summary>
public sealed record EndSimulationRunResponse(
    bool Ended,
    bool RequiresConfirmation,
    string? Message,
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    DateTime? EndedAtUtc = null);
