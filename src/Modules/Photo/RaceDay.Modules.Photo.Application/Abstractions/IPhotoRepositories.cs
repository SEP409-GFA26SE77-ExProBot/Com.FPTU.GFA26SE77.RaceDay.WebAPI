using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Photo.Application.Abstractions;

public interface IPhotoUnitOfWork : IUnitOfWork;

public interface IPhotoAssetRepository
{
    Task<PhotoAsset?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PhotoAsset?> GetByIdWithTagsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> ListByEventAndStatusesAsync(
        Guid eventId,
        IReadOnlyCollection<PhotoStatus> statuses,
        int skip,
        int take,
        CancellationToken cancellationToken = default,
        bool? isPublished = null,
        string? bibFilter = null,
        string? zoneFilter = null);
    Task<int> CountByEventAndStatusesAsync(
        Guid eventId,
        IReadOnlyCollection<PhotoStatus> statuses,
        CancellationToken cancellationToken = default,
        bool? isPublished = null,
        string? bibFilter = null,
        string? zoneFilter = null);
    Task<PhotoAsset?> ClaimNextQueuedAsync(
        string ocrJobId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> ListPendingForProcessAsync(
        Guid eventId,
        int take,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> ListFailedForProcessAsync(
        Guid eventId,
        int take,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> ListStuckProcessingByEventAsync(
        Guid eventId,
        TimeSpan olderThan,
        int take,
        CancellationToken cancellationToken = default);
    Task<PhotoAnalyticsSnapshot> GetEventAnalyticsSnapshotAsync(
        Guid eventId,
        TimeSpan stuckThreshold,
        CancellationToken cancellationToken = default,
        string? window = null,
        DateOnly? date = null);
    Task<IReadOnlyList<PhotoAsset>> ListQueuedAsync(
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Processing lâu hơn threshold — thường do worker restart / OCR timeout.</summary>
    Task<IReadOnlyList<PhotoAsset>> ListStuckProcessingAsync(
        TimeSpan olderThan,
        int take,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> SearchByEventAndBibAsync(
        Guid eventId,
        string bibNormalized,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
    Task<int> CountSearchByEventAndBibAsync(
        Guid eventId,
        string bibNormalized,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoAsset>> SearchByEventAndBibsAsync(
        Guid eventId,
        IReadOnlyCollection<string> bibsNormalized,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
    Task<int> CountSearchByEventAndBibsAsync(
        Guid eventId,
        IReadOnlyCollection<string> bibsNormalized,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> ListSearchableEventIdsAsync(
        CancellationToken cancellationToken = default);
    Task<bool> ExistsShaAsync(
        Guid eventId,
        string contentSha256,
        CancellationToken cancellationToken = default);
    Task AddAsync(PhotoAsset photo, CancellationToken cancellationToken = default);
    void Update(PhotoAsset photo);

    /// <summary>Hard-delete tags then reload aggregate (avoids EF collection concurrency on OCR apply).</summary>
    Task<PhotoAsset?> ReloadForOcrApplyAsync(Guid photoId, CancellationToken cancellationToken = default);
}

public sealed record PhotoAnalyticsSnapshot(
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
    IReadOnlyList<(string Bucket, string Label, int Count)> ConfidenceHistogram,
    IReadOnlyList<(string HourLabel, int Matched, int Review, int Discarded, int Failed)> HourlyThroughput,
    IReadOnlyList<(string Zone, int Total, int Matched, int Published, int Review, int Failed, int Discarded)> ZoneBreakdown,
    IReadOnlyList<(string Code, int Count)> TopDiscardReasons,
    string Window = "all",
    string? SelectedDate = null,
    IReadOnlyList<(string Date, string Label, int Matched, int Review, int Discarded, int Failed)>? DailyThroughput = null,
    IReadOnlyList<(string Date, string Label, int Count)>? AvailableDates = null,
    int TimingSampleCount = 0,
    int MeasuredTimingSampleCount = 0,
    double TotalProcessingSeconds = 0d,
    double MinProcessingSeconds = 0d,
    double MaxProcessingSeconds = 0d,
    double TotalOcrConfidenceSum = 0d,
    IReadOnlyList<PhotoTimingSampleSnapshot>? RecentProcessedSamples = null);

public sealed record PhotoTimingSampleSnapshot(
    Guid PhotoId,
    string? FileName,
    string Status,
    bool IsPublished,
    IReadOnlyList<string> Bibs,
    double? AvgTagConfidence,
    DateTime CreatedAtUtc,
    DateTime? OcrStartedAtUtc,
    DateTime? OcrCompletedAtUtc,
    double DurationSeconds,
    string TimingSource);

public interface IPhotoOcrConfigRepository
{
    Task<PhotoOcrConfig?> GetSingletonAsync(CancellationToken cancellationToken = default);
    Task AddAsync(PhotoOcrConfig config, CancellationToken cancellationToken = default);
    void Update(PhotoOcrConfig config);
}

public interface IPhotoDisputeRepository
{
    Task<PhotoDispute?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoDispute>> ListOpenByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PhotoDispute>> ListByReporterAsync(
        Guid reporterUserId,
        CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<(PhotoDispute Dispute, string? PhotoUrl)> Items, int TotalCount, int OpenCount)> SearchByReporterPagedAsync(
        Guid reporterUserId,
        string? status,
        string? kind,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task AddAsync(PhotoDispute dispute, CancellationToken cancellationToken = default);
    void Update(PhotoDispute dispute);
}

public sealed record OcrEnqueueTag(string Bib, double Confidence, IReadOnlyList<double>? Bbox);

/// <summary>
/// OCR service may return the full result synchronously (standalone mode)
/// or only acknowledge the job (async + callback later).
/// </summary>
public sealed record OcrEnqueueResult(
    string RemoteJobId,
    string? Status = null,
    string? DuplicateOf = null,
    IReadOnlyList<OcrEnqueueTag>? Tags = null,
    IReadOnlyList<string>? Reasons = null,
    bool HasInlineResult = false,
    int? LatencyMs = null);

public interface IOcrClient
{
    bool IsConfigured { get; }

    Task<OcrEnqueueResult> EnqueueJobAsync(
        Guid jobId,
        Guid eventId,
        Guid photoId,
        string imageUrl,
        string bibRosterVersion,
        IReadOnlyList<string>? rosterBibs,
        CancellationToken cancellationToken = default);
}

/// <summary>Server-side fetch ảnh (bypass CORS trình duyệt) để runner tải về.</summary>
public interface IPhotoContentFetcher
{
    Task<PhotoContentBytes> FetchAsync(string fileUrl, CancellationToken cancellationToken = default);
}

public sealed record PhotoContentBytes(
    byte[] Content,
    string ContentType);
