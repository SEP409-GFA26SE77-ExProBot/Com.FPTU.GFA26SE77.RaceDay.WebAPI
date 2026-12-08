using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public sealed class OfflineTimingRecorder(OfflineTimingStore store) : IOfflineTimingCapture
{
    private readonly object _gate = new();
    private OfflineTimingScope? _scope;

    public OfflineTimingStore Store { get; } = store;

    public void Use(OfflineTimingScope? scope)
    {
        lock (_gate)
        {
            _scope = scope;
        }
    }

    public OfflineCaptureResult Capture(string readerId, string epc, DateTime observedAtUtc, string timestampSource)
    {
        OfflineTimingScope? scope;
        lock (_gate)
        {
            scope = _scope;
        }

        if (scope is null || !string.Equals(scope.ReaderId, readerId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return OfflineCaptureResult.NotRecording();
        }

        var recorded = Store.Record(scope, epc, observedAtUtc, timestampSource);
        return recorded.Status switch
        {
            OfflineCaptureStatus.Saved => OfflineCaptureResult.Saved(recorded.Lap!.ReadId, scope.CheckpointId),
            OfflineCaptureStatus.Duplicate => OfflineCaptureResult.Duplicate(recorded.Lap?.ReadId ?? Guid.Empty, scope.CheckpointId),
            OfflineCaptureStatus.WriteFailed => OfflineCaptureResult.WriteFailed(scope.CheckpointId, recorded.Message ?? "Không ghi được timing."),
            _ => OfflineCaptureResult.NotRecording()
        };
    }
}
