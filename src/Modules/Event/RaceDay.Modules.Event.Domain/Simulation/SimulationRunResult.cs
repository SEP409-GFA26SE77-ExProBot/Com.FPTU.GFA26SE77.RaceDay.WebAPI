using RaceDay.Shared.Domain.Abstractions;

namespace RaceDay.Modules.Event.Domain.Simulation;

/// <summary>
/// Persistence model của một kết quả Simulation đã Commit.
/// Phase 3.2B chỉ map schema; writer/lifecycle thuộc phase sau.
/// EventId, DistanceId, RegistrationId và CommittedByUserId là logical reference.
/// </summary>
public sealed class SimulationRunResult : Entity
{
    public const int BibNumberMaxLength = 30;
    public const int RunnerNameMaxLength = 100;
    public const int StatusMaxLength = 20;
    public const int InvalidationReasonMaxLength = 500;

    public Guid RunId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public string BibNumber { get; private set; } = string.Empty;
    public string RunnerName { get; private set; } = string.Empty;
    public double DistanceKm { get; private set; }
    public long ResultSeconds { get; private set; }
    public long FinishSimMicroseconds { get; private set; }
    public DateTime OfficialStartAtUtc { get; private set; }
    public DateTime FinishedAtUtc { get; private set; }
    public DateTime CommittedAtUtc { get; private set; }
    public Guid CommittedByUserId { get; private set; }
    public int Seed { get; private set; }
    public int ExpectedCheckpointCount { get; private set; }
    public int RecordedCheckpointCount { get; private set; }
    public SimulationRunResultStatus Status { get; private set; } = SimulationRunResultStatus.Active;
    public DateTime? InvalidatedAtUtc { get; private set; }
    public Guid? InvalidatedByUserId { get; private set; }
    public string? InvalidationReason { get; private set; }
    public DateTime? SupersededAtUtc { get; private set; }
    public Guid? SupersededByResultId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private SimulationRunResult()
    {
    }
}
