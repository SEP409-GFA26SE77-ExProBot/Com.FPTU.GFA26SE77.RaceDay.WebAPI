using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Modules.Photo.Infrastructure.Persistence;

namespace RaceDay.Modules.Photo.Infrastructure.Repositories;

public sealed class PhotoAssetRepository(PhotoDbContext db) : IPhotoAssetRepository
{
    private static readonly PhotoStatus[] Searchable =
    [
        PhotoStatus.Matched,
        PhotoStatus.ManualCorrected
    ];

    public Task<PhotoAsset?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Photos.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<PhotoAsset?> GetByIdWithTagsAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Photos.Include(x => x.Tags).FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PhotoAsset>> ListByEventAndStatusesAsync(
        Guid eventId,
        IReadOnlyCollection<PhotoStatus> statuses,
        int skip,
        int take,
        CancellationToken cancellationToken = default,
        bool? isPublished = null,
        string? bibFilter = null,
        string? zoneFilter = null)
    {
        var q = BuildPhotographerFilterQuery(eventId, statuses, isPublished, bibFilter, zoneFilter);
        return await q
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountByEventAndStatusesAsync(
        Guid eventId,
        IReadOnlyCollection<PhotoStatus> statuses,
        CancellationToken cancellationToken = default,
        bool? isPublished = null,
        string? bibFilter = null,
        string? zoneFilter = null)
    {
        var q = db.Photos.AsNoTracking()
            .Where(x => x.EventId == eventId && statuses.Contains(x.Status));
        if (isPublished is not null)
        {
            q = q.Where(x => x.IsPublished == isPublished.Value);
        }

        if (!string.IsNullOrWhiteSpace(bibFilter))
        {
            var b = bibFilter.Trim().ToUpperInvariant();
            q = q.Where(x => x.Tags.Any(t => t.BibNormalized.Contains(b)));
        }

        if (!string.IsNullOrWhiteSpace(zoneFilter))
        {
            var z = zoneFilter.Trim();
            q = q.Where(x => x.Zone != null && x.Zone == z);
        }

        return q.CountAsync(cancellationToken);
    }

    private IQueryable<PhotoAsset> BuildPhotographerFilterQuery(
        Guid eventId,
        IReadOnlyCollection<PhotoStatus> statuses,
        bool? isPublished,
        string? bibFilter,
        string? zoneFilter)
    {
        var q = db.Photos.AsNoTracking()
            .Include(x => x.Tags)
            .Where(x => x.EventId == eventId && statuses.Contains(x.Status));
        if (isPublished is not null)
        {
            q = q.Where(x => x.IsPublished == isPublished.Value);
        }

        if (!string.IsNullOrWhiteSpace(bibFilter))
        {
            var b = bibFilter.Trim().ToUpperInvariant();
            q = q.Where(x => x.Tags.Any(t => t.BibNormalized.Contains(b)));
        }

        if (!string.IsNullOrWhiteSpace(zoneFilter))
        {
            var z = zoneFilter.Trim();
            q = q.Where(x => x.Zone != null && x.Zone == z);
        }

        return q;
    }

    public async Task<PhotoAsset?> ClaimNextQueuedAsync(
        string ocrJobId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        if (db.Database.IsNpgsql())
        {
            var claimedIds = await db.Database
                .SqlQuery<Guid>($"""
                    UPDATE photo.photos
                    SET "Status" = 'Processing',
                        "OcrJobId" = {ocrJobId},
                        "OcrStartedAtUtc" = {now},
                        "UpdatedAtUtc" = {now}
                    WHERE "Id" = (
                        SELECT "Id"
                        FROM photo.photos
                        WHERE "Status" = 'Queued'
                        ORDER BY "CreatedAtUtc"
                        LIMIT 1
                        FOR UPDATE SKIP LOCKED
                    )
                    RETURNING "Id"
                    """)
                .ToListAsync(cancellationToken);
            if (claimedIds.Count == 0)
            {
                return null;
            }

            return await db.Photos
                .Include(x => x.Tags)
                .FirstOrDefaultAsync(x => x.Id == claimedIds[0], cancellationToken);
        }

        var next = await db.Photos
            .Where(x => x.Status == PhotoStatus.Queued)
            .OrderBy(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (next is null)
        {
            return null;
        }

        next.MarkProcessing(ocrJobId);
        await db.SaveChangesAsync(cancellationToken);
        return next;
    }

    public async Task<IReadOnlyList<PhotoAsset>> ListPendingForProcessAsync(
        Guid eventId,
        int take,
        CancellationToken cancellationToken = default)
        => await db.Photos
            .Where(x =>
                x.EventId == eventId
                && (x.Status == PhotoStatus.Pending || x.Status == PhotoStatus.Failed))
            .OrderBy(x => x.CreatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PhotoAsset>> ListFailedForProcessAsync(
        Guid eventId,
        int take,
        CancellationToken cancellationToken = default)
        => await db.Photos
            .Where(x => x.EventId == eventId && x.Status == PhotoStatus.Failed)
            .OrderBy(x => x.CreatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PhotoAsset>> ListStuckProcessingByEventAsync(
        Guid eventId,
        TimeSpan olderThan,
        int take,
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow - olderThan;
        return await db.Photos
            .Where(x =>
                x.EventId == eventId
                && x.Status == PhotoStatus.Processing
                && x.UpdatedAtUtc < cutoff)
            .OrderBy(x => x.UpdatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<PhotoAnalyticsSnapshot> GetEventAnalyticsSnapshotAsync(
        Guid eventId,
        TimeSpan stuckThreshold,
        CancellationToken cancellationToken = default,
        string? window = null,
        DateOnly? date = null)
    {
        var now = DateTime.UtcNow;
        var vnOffset = TimeSpan.FromHours(7);
        var nowVn = now + vnOffset;
        var stuckCutoff = now - stuckThreshold;
        var lastHour = now.AddHours(-1);
        var last24Hours = now.AddHours(-24);

        var normWindow = (window ?? "all").Trim().ToLowerInvariant();
        if (normWindow is not ("all" or "24h" or "7d" or "30d"))
        {
            normWindow = "all";
        }
        if (date is not null)
        {
            normWindow = "date";
        }

        var allRows = await db.Photos.AsNoTracking()
            .Where(x => x.EventId == eventId)
            .Select(x => new
            {
                x.Id,
                x.OriginalFileName,
                x.Status,
                x.IsPublished,
                x.PublishedAtUtc,
                x.Zone,
                x.DiscardReason,
                x.SizeBytes,
                x.CreatedAtUtc,
                x.UpdatedAtUtc,
                x.OcrStartedAtUtc,
                x.OcrCompletedAtUtc,
                x.OcrDurationMs
            })
            .ToListAsync(cancellationToken);

        static DateTime ResolveOcrTimeUtc(
            DateTime createdUtc,
            DateTime updatedUtc,
            bool isPublished,
            DateTime? publishedUtc,
            DateTime? ocrCompletedUtc)
        {
            if (ocrCompletedUtc is not null)
            {
                return ocrCompletedUtc.Value;
            }

            // Legacy fallback: Publish() gọi Touch() cập nhật UpdatedAtUtc — tránh lệch giờ OCR & độ trễ.
            if (isPublished
                && publishedUtc is not null
                && Math.Abs((updatedUtc - publishedUtc.Value).TotalSeconds) <= 2)
            {
                return createdUtc;
            }

            return updatedUtc > createdUtc ? updatedUtc : createdUtc;
        }

        var availableDates = allRows
            .Select(r => DateOnly.FromDateTime(
                ResolveOcrTimeUtc(r.CreatedAtUtc, r.UpdatedAtUtc, r.IsPublished, r.PublishedAtUtc, r.OcrCompletedAtUtc) + vnOffset))
            .GroupBy(d => d)
            .OrderByDescending(g => g.Key)
            .Select(g => (g.Key.ToString("yyyy-MM-dd"), g.Key.ToString("dd/MM/yyyy"), g.Count()))
            .ToList();

        DateTime? windowCutoff = normWindow switch
        {
            "24h" => now.AddHours(-24),
            "7d" => now.AddDays(-7),
            "30d" => now.AddDays(-30),
            _ => null
        };

        var rows = allRows.Where(r =>
        {
            var activityUtc = ResolveOcrTimeUtc(
                r.CreatedAtUtc, r.UpdatedAtUtc, r.IsPublished, r.PublishedAtUtc, r.OcrCompletedAtUtc);
            if (date is not null)
            {
                return DateOnly.FromDateTime(activityUtc + vnOffset) == date.Value;
            }

            if (windowCutoff is not null)
            {
                return activityUtc >= windowCutoff.Value;
            }

            return true;
        }).ToList();

        var hasTimeFilter = date is not null || windowCutoff is not null;
        var filteredPhotoIds = hasTimeFilter
            ? rows.Select(r => r.Id).ToHashSet()
            : null;

        var rawTags = await (
            from t in db.PhotoTags.AsNoTracking()
            join p in db.Photos.AsNoTracking() on t.PhotoId equals p.Id
            where p.EventId == eventId
            select new { t.PhotoId, t.BibNormalized, t.Source, t.Confidence }
        ).ToListAsync(cancellationToken);

        var tags = filteredPhotoIds is null
            ? rawTags
            : rawTags.Where(t => filteredPhotoIds.Contains(t.PhotoId)).ToList();

        var tagsByPhoto = tags
            .GroupBy(t => t.PhotoId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rawDisputes = await db.PhotoDisputes.AsNoTracking()
            .Where(d => d.EventId == eventId)
            .Select(d => new { d.Status, d.Kind, d.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        var disputeRows = rawDisputes.Where(d =>
        {
            if (date is not null)
            {
                return DateOnly.FromDateTime(d.CreatedAtUtc + vnOffset) == date.Value;
            }

            if (windowCutoff is not null)
            {
                return d.CreatedAtUtc >= windowCutoff.Value;
            }

            return true;
        }).ToList();

        var statusCounts = new Dictionary<PhotoStatus, int>();
        var stuckProcessing = 0;
        var readyToPublish = 0;
        var published = 0;
        long totalBytes = 0;
        var sizedCount = 0;
        var measuredSamples = new List<PhotoTimingSampleSnapshot>();
        var legacyCleanSamples = new List<PhotoTimingSampleSnapshot>();
        var legacyFallbackSamples = new List<PhotoTimingSampleSnapshot>();
        var lastHourProcessed = 0;
        var last24HoursProcessed = 0;
        var reasonCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var zoneMap = new Dictionary<string, (int Total, int Matched, int Published, int Review, int Failed, int Discarded)>(StringComparer.Ordinal);

        // 24 giờ gần nhất (hoặc full 00:00..23:00 của ngày được chọn) theo UTC+7
        var baseStartHourVn = date is not null
            ? date.Value.ToDateTime(TimeOnly.MinValue)
            : new DateTime(nowVn.Year, nowVn.Month, nowVn.Day, nowVn.Hour, 0, 0).AddHours(-23);
        var hourlyBuckets = Enumerable.Range(0, 24)
            .Select(i => baseStartHourVn.AddHours(i))
            .ToArray();
        var hourlyMap = hourlyBuckets.ToDictionary(
            h => h,
            _ => (Matched: 0, Review: 0, Discarded: 0, Failed: 0));
        var dailyMap = new Dictionary<DateOnly, (int Matched, int Review, int Discarded, int Failed)>();

        foreach (var r in rows)
        {
            statusCounts[r.Status] = statusCounts.GetValueOrDefault(r.Status) + 1;
            if (r.Status == PhotoStatus.Processing && r.UpdatedAtUtc < stuckCutoff)
            {
                stuckProcessing++;
            }

            if (r.Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected)
            {
                if (r.IsPublished) published++;
                else readyToPublish++;
            }

            if (r.SizeBytes is > 0)
            {
                totalBytes += r.SizeBytes.Value;
                sizedCount++;
            }

            var publishTouched = r.IsPublished
                && r.PublishedAtUtc is not null
                && Math.Abs((r.UpdatedAtUtc - r.PublishedAtUtc.Value).TotalSeconds) <= 2;
            var ocrTimeUtc = r.OcrCompletedAtUtc
                ?? (publishTouched ? r.CreatedAtUtc : r.UpdatedAtUtc);

            var isTerminalOrProcessed = r.Status is PhotoStatus.Matched
                or PhotoStatus.ManualCorrected
                or PhotoStatus.NeedsReview
                or PhotoStatus.RunnerReported
                or PhotoStatus.Discarded
                or PhotoStatus.Failed;
            if (isTerminalOrProcessed)
            {
                tagsByPhoto.TryGetValue(r.Id, out var photoTags);
                var sampleBibs = photoTags is { Count: > 0 }
                    ? photoTags.Select(t => t.BibNormalized).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : [];
                var photoOcrTags = photoTags?.Where(t => t.Source == PhotoTagSource.Ocr).ToList();
                double? avgPhotoConf = photoOcrTags is { Count: > 0 }
                    ? Math.Round(photoOcrTags.Average(t => t.Confidence), 4)
                    : null;
                var statusLabel = r.Status.ToString().ToLowerInvariant();

                if (r.OcrDurationMs is > 0)
                {
                    var secs = Math.Round(r.OcrDurationMs.Value / 1000.0, 3);
                    measuredSamples.Add(new PhotoTimingSampleSnapshot(
                        r.Id,
                        r.OriginalFileName,
                        statusLabel,
                        r.IsPublished,
                        sampleBibs,
                        avgPhotoConf,
                        r.CreatedAtUtc,
                        r.OcrStartedAtUtc,
                        r.OcrCompletedAtUtc ?? ocrTimeUtc,
                        secs,
                        "measured_ocr"));
                }
                else if (r.OcrStartedAtUtc.HasValue
                         && r.OcrCompletedAtUtc.HasValue
                         && r.OcrCompletedAtUtc.Value >= r.OcrStartedAtUtc.Value)
                {
                    var secs = Math.Round((r.OcrCompletedAtUtc.Value - r.OcrStartedAtUtc.Value).TotalSeconds, 3);
                    if (secs <= 3600)
                    {
                        measuredSamples.Add(new PhotoTimingSampleSnapshot(
                            r.Id,
                            r.OriginalFileName,
                            statusLabel,
                            r.IsPublished,
                            sampleBibs,
                            avgPhotoConf,
                            r.CreatedAtUtc,
                            r.OcrStartedAtUtc,
                            r.OcrCompletedAtUtc,
                            secs,
                            "measured_ocr"));
                    }
                }
                else if (!publishTouched)
                {
                    var secs = Math.Round((r.UpdatedAtUtc - r.CreatedAtUtc).TotalSeconds, 3);
                    if (secs >= 0 && secs <= 3600)
                    {
                        legacyCleanSamples.Add(new PhotoTimingSampleSnapshot(
                            r.Id,
                            r.OriginalFileName,
                            statusLabel,
                            r.IsPublished,
                            sampleBibs,
                            avgPhotoConf,
                            r.CreatedAtUtc,
                            null,
                            r.UpdatedAtUtc,
                            secs,
                            "legacy_updated_minus_created"));
                    }
                    else if (secs > 3600 && secs <= 86400)
                    {
                        legacyFallbackSamples.Add(new PhotoTimingSampleSnapshot(
                            r.Id,
                            r.OriginalFileName,
                            statusLabel,
                            r.IsPublished,
                            sampleBibs,
                            avgPhotoConf,
                            r.CreatedAtUtc,
                            null,
                            r.UpdatedAtUtc,
                            secs,
                            "legacy_updated_minus_created"));
                    }
                }

                if (ocrTimeUtc >= lastHour) lastHourProcessed++;
                if (ocrTimeUtc >= last24Hours) last24HoursProcessed++;

                var vnTime = ocrTimeUtc + vnOffset;
                var hKey = new DateTime(vnTime.Year, vnTime.Month, vnTime.Day, vnTime.Hour, 0, 0);
                if (hourlyMap.TryGetValue(hKey, out var cur))
                {
                    cur = r.Status switch
                    {
                        PhotoStatus.Matched or PhotoStatus.ManualCorrected => (cur.Matched + 1, cur.Review, cur.Discarded, cur.Failed),
                        PhotoStatus.NeedsReview or PhotoStatus.RunnerReported => (cur.Matched, cur.Review + 1, cur.Discarded, cur.Failed),
                        PhotoStatus.Discarded => (cur.Matched, cur.Review, cur.Discarded + 1, cur.Failed),
                        PhotoStatus.Failed => (cur.Matched, cur.Review, cur.Discarded, cur.Failed + 1),
                        _ => cur
                    };
                    hourlyMap[hKey] = cur;
                }

                var dKey = DateOnly.FromDateTime(vnTime);
                var dCur = dailyMap.GetValueOrDefault(dKey);
                dailyMap[dKey] = r.Status switch
                {
                    PhotoStatus.Matched or PhotoStatus.ManualCorrected => (dCur.Matched + 1, dCur.Review, dCur.Discarded, dCur.Failed),
                    PhotoStatus.NeedsReview or PhotoStatus.RunnerReported => (dCur.Matched, dCur.Review + 1, dCur.Discarded, dCur.Failed),
                    PhotoStatus.Discarded => (dCur.Matched, dCur.Review, dCur.Discarded + 1, dCur.Failed),
                    PhotoStatus.Failed => (dCur.Matched, dCur.Review, dCur.Discarded, dCur.Failed + 1),
                    _ => dCur
                };
            }

            if (r.Status is PhotoStatus.Discarded or PhotoStatus.Failed
                && !string.IsNullOrWhiteSpace(r.DiscardReason))
            {
                var primaryReason = r.DiscardReason
                    .Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault() ?? r.DiscardReason.Trim();
                reasonCounts[primaryReason] = reasonCounts.GetValueOrDefault(primaryReason) + 1;
            }

            var zone = string.IsNullOrWhiteSpace(r.Zone) ? "Chưa gán vị trí" : r.Zone.Trim();
            var z = zoneMap.GetValueOrDefault(zone);
            zoneMap[zone] = (
                z.Total + 1,
                z.Matched + (r.Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected ? 1 : 0),
                z.Published + (r.IsPublished && r.Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected ? 1 : 0),
                z.Review + (r.Status is PhotoStatus.NeedsReview or PhotoStatus.RunnerReported ? 1 : 0),
                z.Failed + (r.Status == PhotoStatus.Failed ? 1 : 0),
                z.Discarded + (r.Status == PhotoStatus.Discarded ? 1 : 0));
        }

        // Ưu tiên mẫu đo chuẩn từ OCR (measured_ocr) để không bị nhiễu bởi thời gian người dùng chờ bấm nút ở dữ liệu cũ;
        // nếu giải chỉ có dữ liệu cũ trước nâng cấp thì fallback về legacy samples để luôn có số liệu đối chiếu minh bạch.
        var activeSamples = measuredSamples.Count > 0
            ? measuredSamples
            : (legacyCleanSamples.Count > 0 ? legacyCleanSamples : legacyFallbackSamples);

        var durations = activeSamples.Select(s => s.DurationSeconds).OrderBy(x => x).ToList();
        var totalProcSec = durations.Count > 0 ? Math.Round(durations.Sum(), 3) : 0d;
        var avgSec = durations.Count > 0 ? Math.Round(totalProcSec / durations.Count, 2) : 0d;
        var minSec = durations.Count > 0 ? Math.Round(durations[0], 2) : 0d;
        var maxSec = durations.Count > 0 ? Math.Round(durations[^1], 2) : 0d;
        var p50Sec = durations.Count > 0 ? Math.Round(Percentile(durations, 0.50), 2) : 0d;
        var p95Sec = durations.Count > 0 ? Math.Round(Percentile(durations, 0.95), 2) : 0d;

        var recentSamples = activeSamples
            .OrderByDescending(s => s.OcrCompletedAtUtc ?? s.CreatedAtUtc)
            .Take(50)
            .ToList();

        var ocrTags = tags.Where(t => t.Source == PhotoTagSource.Ocr).ToList();
        var manualTagCount = tags.Count - ocrTags.Count;
        var totalConfSum = ocrTags.Count > 0 ? Math.Round(ocrTags.Sum(t => t.Confidence), 4) : 0d;
        var avgConf = ocrTags.Count > 0 ? Math.Round(totalConfSum / ocrTags.Count, 4) : 0d;

        var c95 = ocrTags.Count(t => t.Confidence >= 0.95);
        var c85 = ocrTags.Count(t => t.Confidence >= 0.85 && t.Confidence < 0.95);
        var c70 = ocrTags.Count(t => t.Confidence >= 0.70 && t.Confidence < 0.85);
        var cLow = ocrTags.Count(t => t.Confidence < 0.70);

        return new PhotoAnalyticsSnapshot(
            TotalPhotos: rows.Count,
            Pending: statusCounts.GetValueOrDefault(PhotoStatus.Pending),
            Queued: statusCounts.GetValueOrDefault(PhotoStatus.Queued),
            Processing: statusCounts.GetValueOrDefault(PhotoStatus.Processing),
            StuckProcessing: stuckProcessing,
            Failed: statusCounts.GetValueOrDefault(PhotoStatus.Failed),
            Matched: statusCounts.GetValueOrDefault(PhotoStatus.Matched),
            ManualCorrected: statusCounts.GetValueOrDefault(PhotoStatus.ManualCorrected),
            NeedsReview: statusCounts.GetValueOrDefault(PhotoStatus.NeedsReview),
            RunnerReported: statusCounts.GetValueOrDefault(PhotoStatus.RunnerReported),
            Discarded: statusCounts.GetValueOrDefault(PhotoStatus.Discarded),
            ReadyToPublish: readyToPublish,
            Published: published,
            OpenDisputes: disputeRows.Count(d => d.Status == PhotoDisputeStatus.Open),
            ApprovedDisputes: disputeRows.Count(d => d.Status == PhotoDisputeStatus.Approved),
            RejectedDisputes: disputeRows.Count(d => d.Status == PhotoDisputeStatus.Rejected),
            OpenWrongTagDisputes: disputeRows.Count(d => d.Status == PhotoDisputeStatus.Open && d.Kind == PhotoDisputeKind.WrongTag),
            OpenRemovalDisputes: disputeRows.Count(d => d.Status == PhotoDisputeStatus.Open && d.Kind == PhotoDisputeKind.Removal),
            TotalStorageBytes: totalBytes,
            AvgSizeBytes: sizedCount > 0 ? Math.Round((double)totalBytes / sizedCount, 0) : 0d,
            AvgProcessingSeconds: avgSec,
            P50ProcessingSeconds: p50Sec,
            P95ProcessingSeconds: p95Sec,
            AvgOcrConfidence: avgConf,
            OcrTagCount: ocrTags.Count,
            ManualTagCount: manualTagCount,
            LastHourProcessed: lastHourProcessed,
            Last24HoursProcessed: last24HoursProcessed,
            ConfidenceHistogram:
            [
                ("gte_95", "≥ 95%", c95),
                ("85_95", "85–95%", c85),
                ("70_85", "70–85%", c70),
                ("lt_70", "< 70%", cLow)
            ],
            HourlyThroughput: hourlyBuckets
                .Select(h =>
                {
                    var p = hourlyMap[h];
                    return ($"{h:HH}:00", p.Matched, p.Review, p.Discarded, p.Failed);
                })
                .ToList(),
            ZoneBreakdown: zoneMap
                .OrderByDescending(kv => kv.Value.Total)
                .Select(kv => (kv.Key, kv.Value.Total, kv.Value.Matched, kv.Value.Published, kv.Value.Review, kv.Value.Failed, kv.Value.Discarded))
                .ToList(),
            TopDiscardReasons: reasonCounts
                .OrderByDescending(kv => kv.Value)
                .Take(6)
                .Select(kv => (kv.Key, kv.Value))
                .ToList(),
            Window: normWindow,
            SelectedDate: date?.ToString("yyyy-MM-dd"),
            DailyThroughput: dailyMap
                .OrderBy(kv => kv.Key)
                .TakeLast(30)
                .Select(kv => (
                    kv.Key.ToString("yyyy-MM-dd"),
                    kv.Key.ToString("dd/MM"),
                    kv.Value.Matched,
                    kv.Value.Review,
                    kv.Value.Discarded,
                    kv.Value.Failed))
                .ToList(),
            AvailableDates: availableDates,
            TimingSampleCount: durations.Count,
            MeasuredTimingSampleCount: measuredSamples.Count,
            TotalProcessingSeconds: totalProcSec,
            MinProcessingSeconds: minSec,
            MaxProcessingSeconds: maxSec,
            TotalOcrConfidenceSum: totalConfSum,
            RecentProcessedSamples: recentSamples);
    }

    private static double Percentile(IReadOnlyList<double> sorted, double q)
    {
        if (sorted.Count == 0) return 0d;
        var pos = (sorted.Count - 1) * q;
        var lo = (int)Math.Floor(pos);
        var hi = (int)Math.Ceiling(pos);
        if (lo == hi) return sorted[lo];
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
    }

    public async Task<IReadOnlyList<PhotoAsset>> ListQueuedAsync(
        int take,
        CancellationToken cancellationToken = default)
        => await db.Photos
            .Where(x => x.Status == PhotoStatus.Queued)
            .OrderBy(x => x.CreatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PhotoAsset>> ListStuckProcessingAsync(
        TimeSpan olderThan,
        int take,
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow - olderThan;
        return await db.Photos
            .Where(x => x.Status == PhotoStatus.Processing && x.UpdatedAtUtc < cutoff)
            .OrderBy(x => x.UpdatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PhotoAsset>> SearchByEventAndBibAsync(
        Guid eventId,
        string bibNormalized,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var bib = bibNormalized.Trim().ToUpperInvariant();
        return await db.Photos.AsNoTracking()
            .Include(x => x.Tags)
            .Where(x =>
                x.EventId == eventId
                && x.IsPublished
                && Searchable.Contains(x.Status)
                && x.Tags.Any(t => t.BibNormalized == bib))
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountSearchByEventAndBibAsync(
        Guid eventId,
        string bibNormalized,
        CancellationToken cancellationToken = default)
    {
        var bib = bibNormalized.Trim().ToUpperInvariant();
        return db.Photos.AsNoTracking()
            .CountAsync(x =>
                x.EventId == eventId
                && x.IsPublished
                && Searchable.Contains(x.Status)
                && x.Tags.Any(t => t.BibNormalized == bib),
                cancellationToken);
    }

    public async Task<IReadOnlyList<PhotoAsset>> SearchByEventAndBibsAsync(
        Guid eventId,
        IReadOnlyCollection<string> bibsNormalized,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var bibs = bibsNormalized
            .Select(b => b.Trim().ToUpperInvariant())
            .Where(b => b.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (bibs.Length == 0)
        {
            return [];
        }

        return await db.Photos.AsNoTracking()
            .Include(x => x.Tags)
            .Where(x =>
                x.EventId == eventId
                && x.IsPublished
                && Searchable.Contains(x.Status)
                && x.Tags.Any(t => bibs.Contains(t.BibNormalized)))
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountSearchByEventAndBibsAsync(
        Guid eventId,
        IReadOnlyCollection<string> bibsNormalized,
        CancellationToken cancellationToken = default)
    {
        var bibs = bibsNormalized
            .Select(b => b.Trim().ToUpperInvariant())
            .Where(b => b.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (bibs.Length == 0)
        {
            return Task.FromResult(0);
        }

        return db.Photos.AsNoTracking()
            .CountAsync(x =>
                x.EventId == eventId
                && x.IsPublished
                && Searchable.Contains(x.Status)
                && x.Tags.Any(t => bibs.Contains(t.BibNormalized)),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListSearchableEventIdsAsync(
        CancellationToken cancellationToken = default)
        => await db.Photos.AsNoTracking()
            .Where(x => x.IsPublished && Searchable.Contains(x.Status))
            .Select(x => x.EventId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsShaAsync(
        Guid eventId,
        string contentSha256,
        CancellationToken cancellationToken = default)
        => db.Photos.AsNoTracking().AnyAsync(
            x => x.EventId == eventId
                 && x.ContentSha256 == contentSha256
                 && x.Status != PhotoStatus.Discarded,
            cancellationToken);

    public async Task AddAsync(PhotoAsset photo, CancellationToken cancellationToken = default)
        => await db.Photos.AddAsync(photo, cancellationToken);

    public void Update(PhotoAsset photo)
    {
        // Already-tracked aggregates (Include tags) must NOT use Update() —
        // it marks new child tags as Modified → concurrency 0-row on INSERT path.
        var entry = db.Entry(photo);
        if (entry.State == EntityState.Detached)
        {
            db.Photos.Update(photo);
        }
    }

    public async Task<PhotoAsset?> ReloadForOcrApplyAsync(
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        await db.PhotoTags
            .Where(t => t.PhotoId == photoId)
            .ExecuteDeleteAsync(cancellationToken);

        foreach (var tracked in db.ChangeTracker.Entries<PhotoAsset>()
                     .Where(e => e.Entity.Id == photoId)
                     .ToList())
        {
            tracked.State = EntityState.Detached;
        }

        foreach (var tracked in db.ChangeTracker.Entries<PhotoTag>()
                     .Where(e => e.Entity.PhotoId == photoId)
                     .ToList())
        {
            tracked.State = EntityState.Detached;
        }

        return await db.Photos
            .Include(x => x.Tags)
            .FirstOrDefaultAsync(x => x.Id == photoId, cancellationToken);
    }
}

public sealed class PhotoDisputeRepository(PhotoDbContext db) : IPhotoDisputeRepository
{
    public Task<PhotoDispute?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.PhotoDisputes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PhotoDispute>> ListOpenByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
        => await db.PhotoDisputes.AsNoTracking()
            .Where(x => x.EventId == eventId && x.Status == PhotoDisputeStatus.Open)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PhotoDispute>> ListByReporterAsync(
        Guid reporterUserId,
        CancellationToken cancellationToken = default)
        => await db.PhotoDisputes.AsNoTracking()
            .Where(x => x.ReporterUserId == reporterUserId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<(PhotoDispute Dispute, string? PhotoUrl)> Items, int TotalCount, int OpenCount)> SearchByReporterPagedAsync(
        Guid reporterUserId,
        string? status,
        string? kind,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = db.PhotoDisputes.AsNoTracking()
            .Where(x => x.ReporterUserId == reporterUserId);

        var openCount = await baseQuery.CountAsync(x => x.Status == PhotoDisputeStatus.Open, cancellationToken);

        var query = baseQuery;
        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<PhotoDisputeStatus>(status.Trim(), true, out var parsedStatus))
        {
            query = query.Where(x => x.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(kind))
        {
            var k = kind.Trim().ToLowerInvariant();
            if (k == "removal")
                query = query.Where(x => x.Kind == PhotoDisputeKind.Removal);
            else if (k is "wrong-tag" or "wrongtag")
                query = query.Where(x => x.Kind == PhotoDisputeKind.WrongTag);
        }

        var total = await query.CountAsync(cancellationToken);
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var pageRows = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);

        var photoIds = pageRows.Select(x => x.PhotoId).Distinct().ToList();
        var photoUrls = photoIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Photos.AsNoTracking()
                .Where(p => photoIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Url, cancellationToken);

        var items = pageRows
            .Select(d => (d, photoUrls.TryGetValue(d.PhotoId, out var u) ? u : null))
            .ToList();

        return (items, total, openCount);
    }

    public async Task AddAsync(PhotoDispute dispute, CancellationToken cancellationToken = default)
        => await db.PhotoDisputes.AddAsync(dispute, cancellationToken);

    public void Update(PhotoDispute dispute) => db.PhotoDisputes.Update(dispute);
}

public sealed class PhotoUnitOfWork(PhotoDbContext db) : IPhotoUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => db.SaveChangesAsync(cancellationToken);
}

public sealed class PhotoOcrConfigRepository(PhotoDbContext db) : IPhotoOcrConfigRepository
{
    public Task<PhotoOcrConfig?> GetSingletonAsync(CancellationToken cancellationToken = default)
        => db.OcrConfigs.FirstOrDefaultAsync(x => x.Id == PhotoOcrConfig.SingletonId, cancellationToken);

    public async Task AddAsync(PhotoOcrConfig config, CancellationToken cancellationToken = default)
        => await db.OcrConfigs.AddAsync(config, cancellationToken);

    public void Update(PhotoOcrConfig config)
    {
        var entry = db.Entry(config);
        if (entry.State == EntityState.Detached)
        {
            db.OcrConfigs.Update(config);
        }
    }
}
