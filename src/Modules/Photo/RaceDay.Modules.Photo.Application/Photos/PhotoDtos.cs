using RaceDay.Modules.Photo.Domain;

namespace RaceDay.Modules.Photo.Application.Photos;

public sealed record PhotoTagDto(
    string Bib,
    double Confidence,
    string Source,
    string? BboxJson = null);

public sealed record PhotoListItemDto(
    Guid Id,
    Guid EventId,
    string Url,
    string Status,
    string? Zone,
    IReadOnlyList<PhotoTagDto> Tags,
    DateTime CreatedAtUtc,
    string? DiscardReason = null,
    bool IsPublished = false,
    DateTime? PublishedAtUtc = null);

public sealed record PhotoDetailDto(
    Guid Id,
    Guid EventId,
    string Url,
    string Status,
    string? Zone,
    string? OriginalFileName,
    string? DiscardReason,
    IReadOnlyList<PhotoTagDto> Tags,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    bool IsPublished = false,
    DateTime? PublishedAtUtc = null);

public sealed record PublicPhotoShareDto(
    Guid Id,
    Guid EventId,
    string Url,
    IReadOnlyList<string> Bibs);

public sealed record PublishPhotosResultDto(int PublishedCount);
public sealed record UnpublishPhotosResultDto(int UnpublishedCount);

public sealed record BulkUploadResultDto(
    int Accepted,
    int SkippedDuplicate,
    IReadOnlyList<Guid> PhotoIds);

public sealed record ProcessPhotosResultDto(
    int QueuedCount,
    int FailedRetriedCount = 0,
    int ReclaimedStuckCount = 0,
    int RemainingPendingCount = 0,
    int ActiveQueueCount = 0);

public sealed record PhotoConfidenceBucketDto(string Bucket, string Label, int Count);
public sealed record PhotoHourlyPointDto(string HourLabel, int Matched, int Review, int Discarded, int Failed);
public sealed record PhotoDailyPointDto(string Date, string Label, int Matched, int Review, int Discarded, int Failed);
public sealed record PhotoAvailableDateDto(string Date, string Label, int Count);
public sealed record PhotoZoneStatDto(string Zone, int Total, int Matched, int Published, int Review, int Failed, int Discarded);
public sealed record PhotoReasonCountDto(string Code, int Count);

public sealed record PhotoAnalyticsDto(
    int TotalPhotos,
    int Pending,
    int Queued,
    int Processing,
    int StuckProcessing,
    int Failed,
    int Matched,
    int ManualCorrected,
    int NeedsReview,
    int RunnerReported,
    int Discarded,
    int ReadyToPublish,
    int Published,
    int OpenDisputes,
    int ApprovedDisputes,
    int RejectedDisputes,
    int OpenWrongTagDisputes,
    int OpenRemovalDisputes,
    long TotalStorageBytes,
    double AvgSizeBytes,
    double AvgProcessingSeconds,
    double P50ProcessingSeconds,
    double P95ProcessingSeconds,
    double AvgOcrConfidence,
    int OcrTagCount,
    int ManualTagCount,
    int LastHourProcessed,
    int Last24HoursProcessed,
    int WorkerMaxParallel,
    double ThresholdAuto,
    double ThresholdReviewMin,
    IReadOnlyList<PhotoConfidenceBucketDto> ConfidenceHistogram,
    IReadOnlyList<PhotoHourlyPointDto> HourlyThroughput,
    IReadOnlyList<PhotoZoneStatDto> ZoneBreakdown,
    IReadOnlyList<PhotoReasonCountDto> TopDiscardReasons,
    string Window = "all",
    string? SelectedDate = null,
    IReadOnlyList<PhotoDailyPointDto>? DailyThroughput = null,
    IReadOnlyList<PhotoAvailableDateDto>? AvailableDates = null);

public sealed record PagedPhotosDto(
    IReadOnlyList<PhotoListItemDto> Items,
    int Page,
    int PageSize,
    int Total);

public static class PhotoDtoMapper
{
    public static string ToApiStatus(PhotoStatus status) => status switch
    {
        PhotoStatus.Pending => "pending",
        PhotoStatus.Queued => "queued",
        PhotoStatus.Processing => "processing",
        PhotoStatus.Matched => "matched",
        PhotoStatus.NeedsReview => "needs_review",
        PhotoStatus.ManualCorrected => "manual_corrected",
        PhotoStatus.Discarded => "discarded",
        PhotoStatus.Failed => "failed",
        PhotoStatus.RunnerReported => "runner_reported",
        _ => status.ToString().ToLowerInvariant()
    };

    public static PhotoListItemDto ToListItem(PhotoAsset p) => new(
        p.Id,
        p.EventId,
        p.Url,
        ToApiStatus(p.Status),
        p.Zone,
        p.Tags.Select(t => new PhotoTagDto(
            t.BibNormalized,
            t.Confidence,
            t.Source == PhotoTagSource.Manual ? "manual" : "ocr",
            t.BboxJson)).ToList(),
        p.CreatedAtUtc,
        p.DiscardReason,
        p.IsPublished,
        p.PublishedAtUtc);

    public static PhotoDetailDto ToDetail(PhotoAsset p) => new(
        p.Id,
        p.EventId,
        p.Url,
        ToApiStatus(p.Status),
        p.Zone,
        p.OriginalFileName,
        p.DiscardReason,
        p.Tags.Select(t => new PhotoTagDto(
            t.BibNormalized,
            t.Confidence,
            t.Source == PhotoTagSource.Manual ? "manual" : "ocr",
            t.BboxJson)).ToList(),
        p.CreatedAtUtc,
        p.UpdatedAtUtc,
        p.IsPublished,
        p.PublishedAtUtc);
}
