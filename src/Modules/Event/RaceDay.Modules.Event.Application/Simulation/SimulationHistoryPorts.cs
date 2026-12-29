using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Simulation;

namespace RaceDay.Modules.Event.Application.Simulation;

public sealed record SimulationHistorySnapshot(
    Guid Id,
    Guid RunId,
    Guid RegistrationId,
    SimulationRunResultStatus Status,
    decimal ResultSeconds,
    DateTime FinishedAtUtc)
{
    public bool MatchesOfficial(RaceDay.Modules.Event.Contracts.Simulation.SimulationRegistrationState row)
        => row.ResultSeconds == ResultSeconds
           && row.FinishedAtUtc is DateTime finished
           && DateTime.SpecifyKind(finished, DateTimeKind.Utc) == DateTime.SpecifyKind(FinishedAtUtc, DateTimeKind.Utc);
}

public interface ISimulationHistoryLookup
{
    Task<SimulationHistorySnapshot?> FindAsync(
        Guid runId,
        Guid registrationId,
        CancellationToken cancellationToken = default);

    Task<SimulationHistorySnapshot?> FindActiveAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);
}

public interface ISimulationHistoryLifecycle
{
    Task InvalidateActiveAsync(
        Guid registrationId,
        Guid? actorUserId,
        string reason,
        CancellationToken cancellationToken = default);

    Task SupersedeActiveAsync(
        Guid registrationId,
        Guid? supersededByResultId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Align Active History with the official values that will be saved in the same unit of work.
    /// Missing official result invalidates. A mismatched official result supersedes.
    /// Does not call SaveChanges.
    /// </summary>
    Task AlignActiveWithOfficialAsync(
        Guid registrationId,
        decimal? resultSeconds,
        DateTime? finishedAtUtc,
        Guid? actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// After the official result is saved, align Active History with the persisted official state.
    /// Missing official result invalidates. A mismatched official result supersedes.
    /// </summary>
    Task ReconcileAfterOfficialChangeAsync(
        Guid registrationId,
        Guid? actorUserId,
        CancellationToken cancellationToken = default);
}

public sealed record OfficialRegistrationSnapshot(
    decimal? ResultSeconds,
    DateTime? FinishedAtUtc,
    DateTime UpdatedAtUtc);

public interface IOfficialRegistrationSnapshotQuery
{
    Task<OfficialRegistrationSnapshot?> GetAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);
}

public sealed record SimulationAtomicFinishRequest(
    Guid RunId,
    Guid EventId,
    Guid DistanceId,
    Guid RegistrationId,
    string Bib,
    string RunnerName,
    int Seed,
    double DistanceKm,
    int ExpectedCheckpointCount,
    Guid CommittedByUserId,
    DateTime OfficialStartAtUtc,
    DateTime FinishedAtUtc,
    decimal ResultSeconds,
    long FinishSimMicroseconds,
    IReadOnlyList<SimulationSplitDraft> Splits);

public interface ISimulationAtomicFinishWriter
{
    /// <summary>
    /// One runner, one EventDbContext transaction: finish, history, passages.
    /// Returns 1 when this call wrote the official finish.
    /// Returns 0 when the conditional finish did not match.
    /// Throws after rollback when history or passage persistence fails.
    /// </summary>
    Task<int> CommitAsync(
        SimulationAtomicFinishRequest request,
        CancellationToken cancellationToken = default);
}
