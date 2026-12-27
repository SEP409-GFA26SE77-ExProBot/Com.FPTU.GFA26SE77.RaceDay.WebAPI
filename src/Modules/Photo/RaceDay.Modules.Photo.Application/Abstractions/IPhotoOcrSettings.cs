using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;

namespace RaceDay.Modules.Photo.Application.Abstractions;

/// <summary>
/// OCR thresholds + Roster Confidence Fusion parameters + worker concurrency.
/// Được nạp từ bảng cấu hình động <see cref="PhotoOcrConfig"/> (do Admin quản lý).
/// </summary>
public interface IPhotoOcrSettings
{
    double ThresholdAuto { get; }
    double ThresholdReviewMin { get; }

    /// <summary>Max photos processed in parallel by WebAPI worker (1–2 recommended on CPU).</summary>
    int WorkerMaxParallel { get; }

    int WorkerIdleDelaySeconds { get; }
    int WorkerBusyDelaySeconds { get; }

    /// <summary>
    /// Tham số công thức hợp nhất độ tin cậy OCR &amp; Roster đang áp dụng.
    /// Nullable để tương thích ngược với các mock/substitute trong unit test (null → dùng Default).
    /// </summary>
    BibFusionParameters? CustomFusionParameters => null;
}

public interface IPhotoOcrSettingsCache
{
    void ApplySnapshot(PhotoOcrConfig config);
}
