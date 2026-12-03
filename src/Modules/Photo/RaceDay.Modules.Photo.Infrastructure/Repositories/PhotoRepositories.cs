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
        bool? isPublished = null)
    {
        var q = db.Photos.AsNoTracking()
            .Include(x => x.Tags)
            .Where(x => x.EventId == eventId && statuses.Contains(x.Status));
        if (isPublished is not null)
        {
            q = q.Where(x => x.IsPublished == isPublished.Value);
        }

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
        bool? isPublished = null)
    {
        var q = db.Photos.AsNoTracking()
            .Where(x => x.EventId == eventId && statuses.Contains(x.Status));
        if (isPublished is not null)
        {
            q = q.Where(x => x.IsPublished == isPublished.Value);
        }

        return q.CountAsync(cancellationToken);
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
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var stuckCutoff = now - stuckThreshold;
        var lastHour = now.AddHours(-1);
        var last24Hours = now.AddHours(-24);

        var rows = await db.Photos.AsNoTracking()
            .Where(x => x.EventId == eventId)
            .Select(x => new
            {
                x.Status,
                x.IsPublished,
                x.Zone,
                x.DiscardReason,
                x.SizeBytes,
                x.CreatedAtUtc,
                x.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var tags = await (
            from t in db.PhotoTags.AsNoTracking()
            join p in db.Photos.AsNoTracking() on t.PhotoId equals p.Id
            where p.EventId == eventId
            select new { t.Source, t.Confidence }
        ).ToListAsync(cancellationToken);

        var disputeRows = await db.PhotoDisputes.AsNoTracking()
            .Where(d => d.EventId == eventId)
            .Select(d => new { d.Status, d.Kind })
            .ToListAsync(cancellationToken);

        var statusCounts = new Dictionary<PhotoStatus, int>();
        var stuckProcessing = 0;
        var readyToPublish = 0;
        var published = 0;
        long totalBytes = 0;
        var sizedCount = 0;
        var durations = new List<double>();
        var lastHourProcessed = 0;
        var last24HoursProcessed = 0;
        var reasonCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var zoneMap = new Dictionary<string, (int Total, int Matched, int Published, int Review, int Failed, int Discarded)>(StringComparer.Ordinal);

        // Last 12 hours hourly buckets in UTC+7 Vietnam time for chart readability
        var vnOffset = TimeSpan.FromHours(7);
        var nowVn = now + vnOffset;
        var currentHourVn = new DateTime(nowVn.Year, nowVn.Month, nowVn.Day, nowVn.Hour, 0, 0);
        var hourlyBuckets = Enumerable.Range(0, 12)
            .Select(i => currentHourVn.AddHours(i - 11))
            .ToArray();
        var hourlyMap = hourlyBuckets.ToDictionary(
            h => h,
            _ => (Matched: 0, Review: 0, Discarded: 0, Failed: 0));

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

            var isTerminalOrProcessed = r.Status is PhotoStatus.Matched
                or PhotoStatus.ManualCorrected
                or PhotoStatus.NeedsReview
                or PhotoStatus.RunnerReported
                or PhotoStatus.Discarded
                or PhotoStatus.Failed;
            if (isTerminalOrProcessed)
            {
                var secs = (r.UpdatedAtUtc - r.CreatedAtUtc).TotalSeconds;
                if (secs >= 0 && secs <= 86400)
                {
                    durations.Add(secs);
                }

                if (r.UpdatedAtUtc >= lastHour) lastHourProcessed++;
                if (r.UpdatedAtUtc >= last24Hours) last24HoursProcessed++;

                var vnTime = r.UpdatedAtUtc + vnOffset;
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

        durations.Sort();
        var avgSec = durations.Count > 0 ? Math.Round(durations.Average(), 2) : 0d;
        var p50Sec = durations.Count > 0 ? Math.Round(Percentile(durations, 0.50), 2) : 0d;
        var p95Sec = durations.Count > 0 ? Math.Round(Percentile(durations, 0.95), 2) : 0d;

        var ocrTags = tags.Where(t => t.Source == PhotoTagSource.Ocr).ToList();
        var manualTagCount = tags.Count - ocrTags.Count;
        var avgConf = ocrTags.Count > 0 ? Math.Round(ocrTags.Average(t => t.Confidence), 4) : 0d;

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
                .ToList());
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

    public async Task AddAsync(PhotoDispute dispute, CancellationToken cancellationToken = default)
        => await db.PhotoDisputes.AddAsync(dispute, cancellationToken);

    public void Update(PhotoDispute dispute) => db.PhotoDisputes.Update(dispute);
}

public sealed class PhotoUnitOfWork(PhotoDbContext db) : IPhotoUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => db.SaveChangesAsync(cancellationToken);
}
