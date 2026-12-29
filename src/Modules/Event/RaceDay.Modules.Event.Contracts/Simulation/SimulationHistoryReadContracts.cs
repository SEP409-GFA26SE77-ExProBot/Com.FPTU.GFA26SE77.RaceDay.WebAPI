namespace RaceDay.Modules.Event.Contracts.Simulation;

public static class SimulationHistoryCompleteness
{
    public const string Complete = "complete";
    public const string Incomplete = "incomplete";
    public const string Unavailable = "unavailable";
}

public sealed record SimulationHistoryCheckpointDto(
    string CheckpointExternalId,
    Guid? EventCheckpointId,
    string CheckpointName,
    string CheckpointType,
    double CheckpointKm,
    int Sequence,
    long SimMicroseconds,
    DateTime PassedAtUtc);

public sealed record SimulationCommittedRunDto(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    int Seed,
    DateTime OfficialStartAtUtc,
    DateTime CommittedAtUtc,
    int RunnerCount,
    int ActiveCount,
    int InvalidatedCount,
    int SupersededCount);

public sealed record SimulationCommittedRunPage(
    Guid EventId,
    Guid DistanceId,
    IReadOnlyList<SimulationCommittedRunDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record SimulationRunRunnerResultDto(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    Guid RegistrationId,
    string Bib,
    string RunnerName,
    double DistanceKm,
    int Seed,
    DateTime OfficialStartAtUtc,
    DateTime FinishedAtUtc,
    decimal ResultSeconds,
    long FinishSimMicroseconds,
    DateTime CommittedAtUtc,
    int ExpectedCheckpointCount,
    int RecordedCheckpointCount,
    string HistoryCompleteness,
    string Status,
    DateTime? InvalidatedAtUtc,
    string? InvalidationReason,
    DateTime? SupersededAtUtc,
    Guid? SupersededByResultId);

public sealed record SimulationRunRunnerResultPage(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    IReadOnlyList<SimulationRunRunnerResultDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record SimulationRunnerHistoryRunDto(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    Guid RegistrationId,
    string Bib,
    string RunnerName,
    double DistanceKm,
    int Seed,
    DateTime OfficialStartAtUtc,
    DateTime FinishedAtUtc,
    decimal ResultSeconds,
    long FinishSimMicroseconds,
    DateTime CommittedAtUtc,
    int ExpectedCheckpointCount,
    int RecordedCheckpointCount,
    string HistoryCompleteness,
    string Status,
    DateTime? InvalidatedAtUtc,
    string? InvalidationReason,
    DateTime? SupersededAtUtc,
    Guid? SupersededByResultId,
    IReadOnlyList<SimulationHistoryCheckpointDto> Checkpoints);

public sealed record SimulationRunnerHistoryPage(
    Guid EventId,
    Guid DistanceId,
    Guid RegistrationId,
    string Bib,
    string RunnerName,
    decimal? OfficialResultSeconds,
    DateTime? OfficialFinishedAtUtc,
    string OfficialHistoryStatus,
    IReadOnlyList<SimulationRunnerHistoryRunDto> Runs,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record SimulationRunnerCheckpointHistoryDto(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    Guid RegistrationId,
    string Bib,
    string RunnerName,
    string Status,
    string HistoryCompleteness,
    int ExpectedCheckpointCount,
    int RecordedCheckpointCount,
    DateTime CommittedAtUtc,
    IReadOnlyList<SimulationHistoryCheckpointDto> Checkpoints);

public interface ISimulationHistoryReadQuery
{
    Task<SimulationCommittedRunPage?> ListCommittedRunsAsync(
        Guid eventId,
        Guid distanceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<SimulationRunRunnerResultPage?> ListRunResultsAsync(
        Guid runId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<SimulationRunnerHistoryPage?> GetRunnerHistoryAsync(
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        Guid? runId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<SimulationRunnerCheckpointHistoryDto?> GetRunnerCheckpointsAsync(
        Guid runId,
        Guid registrationId,
        CancellationToken cancellationToken = default);

    Task<Guid?> FindEventIdByRunAsync(Guid runId, CancellationToken cancellationToken = default);
}
