namespace RaceDay.RfidGateway.Timing;

public enum OfflineCaptureStatus
{
    Saved,
    Duplicate,
    NotRecording,
    WriteFailed
}

public sealed record OfflineCaptureResult(
    OfflineCaptureStatus Status,
    Guid? ReadId,
    Guid? CheckpointId,
    string? Message)
{
    public static OfflineCaptureResult Saved(Guid readId, Guid checkpointId) =>
        new(OfflineCaptureStatus.Saved, readId, checkpointId, null);

    public static OfflineCaptureResult Duplicate(Guid readId, Guid checkpointId) =>
        new(OfflineCaptureStatus.Duplicate, readId, checkpointId, null);

    public static OfflineCaptureResult NotRecording() =>
        new(OfflineCaptureStatus.NotRecording, null, null, null);

    public static OfflineCaptureResult WriteFailed(Guid checkpointId, string message) =>
        new(OfflineCaptureStatus.WriteFailed, null, checkpointId, message);
}

/// <summary>
/// Ghi một lượt checkpoint trên máy. Vòng đọc không chờ HTTP sau lời gọi này.
/// </summary>
public interface IOfflineTimingCapture
{
    OfflineCaptureResult Capture(string readerId, string epc, DateTime observedAtUtc, string timestampSource);
}
