using MediatR;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Application.Photos;

public sealed record ListPhotographerPhotosQuery(
    Guid EventId,
    string Bucket,
    int Page = 1,
    int PageSize = 50,
    string? Bib = null,
    string? Zone = null) : IRequest<PagedPhotosDto>;

public sealed class ListPhotographerPhotosQueryHandler(
    IPhotoAssetRepository photos,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess) : IRequestHandler<ListPhotographerPhotosQuery, PagedPhotosDto>
{
    public async Task<PagedPhotosDto> Handle(
        ListPhotographerPhotosQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var bucket = request.Bucket.Trim().ToLowerInvariant();
        PhotoStatus[] statuses;
        bool? publishedFilter = null;
        switch (bucket)
        {
            case "pending":
                statuses =
                [
                    PhotoStatus.Pending, PhotoStatus.Queued, PhotoStatus.Processing, PhotoStatus.Failed
                ];
                break;
            case "failed":
                statuses = [PhotoStatus.Failed];
                break;
            case "queue":
                statuses =
                [
                    PhotoStatus.Queued, PhotoStatus.Processing
                ];
                break;
            case "matched":
                statuses = [PhotoStatus.Matched, PhotoStatus.ManualCorrected];
                break;
            case "ready":
                // Đã khớp OCR/sửa tay nhưng chưa public cho runner.
                statuses = [PhotoStatus.Matched, PhotoStatus.ManualCorrected];
                publishedFilter = false;
                break;
            case "published":
                statuses = [PhotoStatus.Matched, PhotoStatus.ManualCorrected];
                publishedFilter = true;
                break;
            case "review":
                statuses = [PhotoStatus.NeedsReview, PhotoStatus.RunnerReported];
                break;
            case "discarded":
                statuses = [PhotoStatus.Discarded];
                break;
            default:
                throw new DomainException(
                    "Bucket phải là pending|queue|failed|matched|ready|published|review|discarded.");
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var skip = (page - 1) * pageSize;

        var total = await photos.CountByEventAndStatusesAsync(
            request.EventId, statuses, cancellationToken, publishedFilter, request.Bib, request.Zone);
        var items = await photos.ListByEventAndStatusesAsync(
            request.EventId, statuses, skip, pageSize, cancellationToken, publishedFilter, request.Bib, request.Zone);

        return new PagedPhotosDto(
            items.Select(PhotoDtoMapper.ToListItem).ToList(),
            page,
            pageSize,
            total);
    }
}

public sealed record GetPhotographerPhotoDetailQuery(
    Guid EventId,
    Guid PhotoId) : IRequest<PhotoDetailDto>;

public sealed class GetPhotographerPhotoDetailQueryHandler(
    IPhotoAssetRepository photos,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess) : IRequestHandler<GetPhotographerPhotoDetailQuery, PhotoDetailDto>
{
    public async Task<PhotoDetailDto> Handle(
        GetPhotographerPhotoDetailQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var photo = await photos.GetByIdWithTagsAsync(request.PhotoId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy ảnh.");
        if (photo.EventId != request.EventId)
        {
            throw new DomainException("Ảnh không thuộc giải này.");
        }

        return PhotoDtoMapper.ToDetail(photo);
    }
}

public sealed record GetPhotoAnalyticsQuery(
    Guid EventId,
    string? Window = null,
    DateOnly? Date = null) : IRequest<PhotoAnalyticsDto>;

public sealed class GetPhotoAnalyticsQueryHandler(
    IPhotoAssetRepository photos,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess,
    IPhotoOcrSettings ocrSettings) : IRequestHandler<GetPhotoAnalyticsQuery, PhotoAnalyticsDto>
{
    public async Task<PhotoAnalyticsDto> Handle(
        GetPhotoAnalyticsQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var snap = await photos.GetEventAnalyticsSnapshotAsync(
            request.EventId,
            TimeSpan.FromMinutes(4),
            cancellationToken,
            request.Window,
            request.Date);

        var fusion = ocrSettings.CustomFusionParameters ?? BibFusionParameters.Default;

        return new PhotoAnalyticsDto(
            TotalPhotos: snap.TotalPhotos,
            Pending: snap.Pending,
            Queued: snap.Queued,
            Processing: snap.Processing,
            StuckProcessing: snap.StuckProcessing,
            Failed: snap.Failed,
            Matched: snap.Matched,
            ManualCorrected: snap.ManualCorrected,
            NeedsReview: snap.NeedsReview,
            RunnerReported: snap.RunnerReported,
            Discarded: snap.Discarded,
            ReadyToPublish: snap.ReadyToPublish,
            Published: snap.Published,
            OpenDisputes: snap.OpenDisputes,
            ApprovedDisputes: snap.ApprovedDisputes,
            RejectedDisputes: snap.RejectedDisputes,
            OpenWrongTagDisputes: snap.OpenWrongTagDisputes,
            OpenRemovalDisputes: snap.OpenRemovalDisputes,
            TotalStorageBytes: snap.TotalStorageBytes,
            AvgSizeBytes: snap.AvgSizeBytes,
            AvgProcessingSeconds: snap.AvgProcessingSeconds,
            P50ProcessingSeconds: snap.P50ProcessingSeconds,
            P95ProcessingSeconds: snap.P95ProcessingSeconds,
            AvgOcrConfidence: snap.AvgOcrConfidence,
            OcrTagCount: snap.OcrTagCount,
            ManualTagCount: snap.ManualTagCount,
            LastHourProcessed: snap.LastHourProcessed,
            Last24HoursProcessed: snap.Last24HoursProcessed,
            WorkerMaxParallel: ocrSettings.WorkerMaxParallel,
            ThresholdAuto: ocrSettings.ThresholdAuto,
            ThresholdReviewMin: ocrSettings.ThresholdReviewMin,
            ConfidenceHistogram: snap.ConfidenceHistogram
                .Select(c => new PhotoConfidenceBucketDto(c.Bucket, c.Label, c.Count))
                .ToList(),
            HourlyThroughput: snap.HourlyThroughput
                .Select(h => new PhotoHourlyPointDto(h.HourLabel, h.Matched, h.Review, h.Discarded, h.Failed))
                .ToList(),
            ZoneBreakdown: snap.ZoneBreakdown
                .Select(z => new PhotoZoneStatDto(z.Zone, z.Total, z.Matched, z.Published, z.Review, z.Failed, z.Discarded))
                .ToList(),
            TopDiscardReasons: snap.TopDiscardReasons
                .Select(r => new PhotoReasonCountDto(r.Code, r.Count))
                .ToList(),
            Window: snap.Window,
            SelectedDate: snap.SelectedDate,
            DailyThroughput: (snap.DailyThroughput ?? [])
                .Select(d => new PhotoDailyPointDto(d.Date, d.Label, d.Matched, d.Review, d.Discarded, d.Failed))
                .ToList(),
            AvailableDates: (snap.AvailableDates ?? [])
                .Select(d => new PhotoAvailableDateDto(d.Date, d.Label, d.Count))
                .ToList(),
            TimingSampleCount: snap.TimingSampleCount,
            MeasuredTimingSampleCount: snap.MeasuredTimingSampleCount,
            TotalProcessingSeconds: snap.TotalProcessingSeconds,
            MinProcessingSeconds: snap.MinProcessingSeconds,
            MaxProcessingSeconds: snap.MaxProcessingSeconds,
            TotalOcrConfidenceSum: snap.TotalOcrConfidenceSum,
            WeightModel: fusion.WeightModel,
            WeightMatch: fusion.WeightMatch,
            MatchAutoMin: fusion.MatchAutoMin,
            MatchReviewMin: fusion.MatchReviewMin,
            MatchBoostMax: fusion.MatchBoostMax,
            AmbiguousPenalty: fusion.AmbiguousPenalty,
            AmbiguousDelta: fusion.AmbiguousDelta,
            ReportSoftCap: fusion.ReportSoftCap,
            RecentProcessedSamples: (snap.RecentProcessedSamples ?? [])
                .Select(s => new PhotoTimingSampleDto(
                    s.PhotoId,
                    s.FileName,
                    s.Status,
                    s.IsPublished,
                    s.Bibs,
                    s.AvgTagConfidence,
                    s.CreatedAtUtc,
                    s.OcrStartedAtUtc,
                    s.OcrCompletedAtUtc,
                    s.DurationSeconds,
                    s.TimingSource))
                .ToList());
    }
}
