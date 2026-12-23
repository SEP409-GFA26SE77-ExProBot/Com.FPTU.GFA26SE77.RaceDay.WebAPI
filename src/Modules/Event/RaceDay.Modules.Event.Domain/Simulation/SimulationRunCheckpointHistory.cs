using RaceDay.Shared.Domain.Abstractions;

namespace RaceDay.Modules.Event.Domain.Simulation;

/// <summary>
/// Persistence model của một split đã Commit thuộc một <see cref="SimulationRunResult"/>.
/// Snapshot checkpoint độc lập với hàng <c>event_checkpoints</c> hiện tại.
/// EventCheckpointId là logical reference, nullable.
/// </summary>
public sealed class SimulationRunCheckpointHistory : Entity
{
    public const int CheckpointExternalIdMaxLength = 64;
    public const int CheckpointNameMaxLength = 200;
    public const int CheckpointTypeMaxLength = 20;

    public Guid SimulationRunResultId { get; private set; }
    public string CheckpointExternalId { get; private set; } = string.Empty;
    public Guid? EventCheckpointId { get; private set; }
    public string CheckpointName { get; private set; } = string.Empty;
    public string CheckpointType { get; private set; } = string.Empty;
    public double CheckpointKm { get; private set; }
    public int Sequence { get; private set; }
    public long SimMicroseconds { get; private set; }
    public DateTime PassedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private SimulationRunCheckpointHistory()
    {
    }
}
