using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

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

    public static SimulationRunCheckpointHistory Create(
        string checkpointExternalId,
        Guid? eventCheckpointId,
        string checkpointName,
        string checkpointType,
        double checkpointKm,
        int sequence,
        long simMicroseconds,
        DateTime officialStartAtUtc,
        DateTime createdAtUtc)
    {
        var externalId = (checkpointExternalId ?? string.Empty).Trim();
        if (externalId.Length == 0 || externalId.Length > CheckpointExternalIdMaxLength)
        {
            throw new DomainException("Checkpoint ExternalId không hợp lệ.");
        }

        var name = (checkpointName ?? string.Empty).Trim();
        if (name.Length == 0 || name.Length > CheckpointNameMaxLength)
        {
            throw new DomainException("Tên checkpoint snapshot không hợp lệ.");
        }

        var type = (checkpointType ?? string.Empty).Trim();
        if (type.Length == 0 || type.Length > CheckpointTypeMaxLength)
        {
            throw new DomainException("Loại checkpoint snapshot không hợp lệ.");
        }

        SimulationHistoryClock.EnsureFinite(checkpointKm, "CheckpointKm");
        if (checkpointKm < 0)
        {
            throw new DomainException("Km checkpoint không được âm.");
        }

        if (sequence < 0)
        {
            throw new DomainException("Sequence checkpoint không được âm.");
        }

        if (simMicroseconds < 0)
        {
            throw new DomainException("SimMicroseconds không được âm.");
        }

        if (eventCheckpointId == Guid.Empty)
        {
            eventCheckpointId = null;
        }

        var created = createdAtUtc.Kind == DateTimeKind.Utc
            ? createdAtUtc
            : DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);

        return new SimulationRunCheckpointHistory
        {
            Id = Guid.NewGuid(),
            CheckpointExternalId = externalId,
            EventCheckpointId = eventCheckpointId,
            CheckpointName = name,
            CheckpointType = type,
            CheckpointKm = checkpointKm,
            Sequence = sequence,
            SimMicroseconds = simMicroseconds,
            PassedAtUtc = SimulationHistoryClock.AddMicroseconds(officialStartAtUtc, simMicroseconds),
            CreatedAtUtc = created
        };
    }

    internal void AttachTo(Guid simulationRunResultId)
    {
        if (simulationRunResultId == Guid.Empty)
        {
            throw new DomainException("SimulationRunResultId không hợp lệ.");
        }

        SimulationRunResultId = simulationRunResultId;
    }
}
