using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Domain;

public sealed class PhotoAsset : AggregateRoot
{
    private readonly List<PhotoTag> _tags = [];

    public Guid EventId { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public string Url { get; private set; } = string.Empty;
    public string? ContentSha256 { get; private set; }
    public string? OriginalFileName { get; private set; }
    public string? ContentType { get; private set; }
    public long? SizeBytes { get; private set; }
    public string? Zone { get; private set; }
    public PhotoStatus Status { get; private set; }
    public string? DiscardReason { get; private set; }
    public string? OcrJobId { get; private set; }
    /// <summary>Thời điểm worker claim và bắt đầu gửi ảnh sang OCR service (tách khỏi thời gian chờ sau upload).</summary>
    public DateTime? OcrStartedAtUtc { get; private set; }
    /// <summary>Thời điểm nhận và áp kết quả OCR xong (không bị ghi đè khi Publish/Unpublish/Sửa tay).</summary>
    public DateTime? OcrCompletedAtUtc { get; private set; }
    /// <summary>Thời gian suy luận OCR thực tế (ms) — ưu tiên latency_ms từ AI service, fallback OcrCompletedAtUtc - OcrStartedAtUtc.</summary>
    public int? OcrDurationMs { get; private set; }
    /// <summary>Photographer phải publish mới hiện trên search runner.</summary>
    public bool IsPublished { get; private set; }
    public DateTime? PublishedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<PhotoTag> Tags => _tags.AsReadOnly();

    private PhotoAsset()
    {
    }

    public static PhotoAsset CreatePending(
        Guid eventId,
        Guid uploadedByUserId,
        string url,
        string? contentSha256,
        string? originalFileName,
        string? contentType,
        long? sizeBytes,
        string? zone = null)
    {
        if (eventId == Guid.Empty)
        {
            throw new DomainException("Thiếu eventId.");
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            throw new DomainException("Thiếu URL ảnh.");
        }

        var now = DateTime.UtcNow;
        return new PhotoAsset
        {
            EventId = eventId,
            UploadedByUserId = uploadedByUserId,
            Url = url.Trim(),
            ContentSha256 = contentSha256?.Trim().ToLowerInvariant(),
            OriginalFileName = originalFileName?.Trim(),
            ContentType = contentType?.Trim(),
            SizeBytes = sizeBytes,
            Zone = zone?.Trim(),
            Status = PhotoStatus.Pending,
            IsPublished = false,
            PublishedAtUtc = null,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void MarkQueued(string? ocrJobId = null)
    {
        if (Status is not (PhotoStatus.Pending or PhotoStatus.Failed or PhotoStatus.Queued))
        {
            throw new DomainException("Chỉ ảnh pending/failed mới đưa vào hàng đợi OCR.");
        }

        Status = PhotoStatus.Queued;
        OcrJobId = ocrJobId;
        OcrStartedAtUtc = null;
        OcrCompletedAtUtc = null;
        OcrDurationMs = null;
        Touch();
    }

    /// <summary>
    /// Worker chết / timeout giữa OCR → Processing kẹt mãi. Cho phép reclaim về Queued.
    /// </summary>
    public void RequeueStuckProcessing()
    {
        if (Status is not PhotoStatus.Processing)
        {
            throw new DomainException("Chỉ ảnh đang Processing mới reclaim về hàng đợi.");
        }

        Status = PhotoStatus.Queued;
        OcrJobId = null;
        OcrStartedAtUtc = null;
        OcrCompletedAtUtc = null;
        OcrDurationMs = null;
        Touch();
    }

    public void MarkProcessing(string? ocrJobId = null)
    {
        if (Status is not (PhotoStatus.Queued or PhotoStatus.Pending or PhotoStatus.Processing))
        {
            throw new DomainException("Ảnh không ở trạng thái chờ xử lý.");
        }

        var wasProcessing = Status == PhotoStatus.Processing;
        Status = PhotoStatus.Processing;
        if (!string.IsNullOrWhiteSpace(ocrJobId))
        {
            OcrJobId = ocrJobId.Trim();
        }

        if (!wasProcessing || OcrStartedAtUtc is null)
        {
            OcrStartedAtUtc = DateTime.UtcNow;
        }

        Touch();
    }

    /// <summary>
    /// Ghi nhận thời lượng xử lý OCR thực tế. Giữ bất biến sau khi OCR xong để Publish/Unpublish/Sửa BIB không làm sai lệch thống kê.
    /// </summary>
    public void RecordOcrTiming(int? reportedLatencyMs = null, DateTime? completedAtUtc = null)
    {
        var done = completedAtUtc ?? DateTime.UtcNow;
        OcrCompletedAtUtc = done;

        if (reportedLatencyMs is > 0)
        {
            OcrDurationMs = Math.Clamp(reportedLatencyMs.Value, 1, 3_600_000);
            OcrStartedAtUtc ??= done.AddMilliseconds(-OcrDurationMs.Value);
            return;
        }

        if (OcrStartedAtUtc.HasValue && done >= OcrStartedAtUtc.Value)
        {
            OcrDurationMs = (int)Math.Clamp(
                Math.Round((done - OcrStartedAtUtc.Value).TotalMilliseconds),
                1,
                3_600_000);
        }
    }

    public void ApplyOcrMatched(IReadOnlyList<(string Bib, double Confidence, string? BboxJson)> tags)
    {
        ReplaceOcrTags(tags);
        Status = PhotoStatus.Matched;
        DiscardReason = null;
        if (OcrCompletedAtUtc is null && OcrStartedAtUtc.HasValue)
        {
            RecordOcrTiming();
        }

        Touch();
    }

    public void ApplyOcrNeedsReview(IReadOnlyList<(string Bib, double Confidence, string? BboxJson)> tags)
    {
        ReplaceOcrTags(tags);
        Status = PhotoStatus.NeedsReview;
        DiscardReason = null;
        IsPublished = false;
        PublishedAtUtc = null;
        if (OcrCompletedAtUtc is null && OcrStartedAtUtc.HasValue)
        {
            RecordOcrTiming();
        }

        Touch();
    }

    public void Discard(string reason)
    {
        if (Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected)
        {
            throw new DomainException(
                "Ảnh đã khớp không discard tại đây — dùng khiếu nại/review workflow.");
        }

        _tags.Clear();
        Status = PhotoStatus.Discarded;
        DiscardReason = string.IsNullOrWhiteSpace(reason) ? "discarded" : reason.Trim();
        Touch();
    }

    public void MarkFailed(string reason)
    {
        Status = PhotoStatus.Failed;
        DiscardReason = reason.Trim();
        if (OcrCompletedAtUtc is null && OcrStartedAtUtc.HasValue)
        {
            RecordOcrTiming();
        }

        Touch();
    }

    public void CorrectBib(string bibNormalized)
        => CorrectBibs([bibNormalized]);

    /// <summary>
    /// Sửa tay 1 hoặc nhiều BIB trên cùng ảnh (hỗ trợ ảnh nhiều VĐV chạy cạnh nhau).
    /// Cho phép sửa từ NeedsReview, RunnerReported hoặc tinh chỉnh trực tiếp Matched / ManualCorrected khi chưa công khai.
    /// Nếu ảnh đang công khai (IsPublished), bắt buộc gỡ công khai (Unpublish) hoặc đi qua quy trình khiếu nại trước.
    /// </summary>
    public void CorrectBibs(IReadOnlyList<string> bibsNormalized)
    {
        if (IsPublished && Status != PhotoStatus.RunnerReported)
        {
            throw new DomainException(
                "Ảnh đang công khai trên thư viện VĐV — cần gỡ khỏi công khai trước khi chỉnh sửa BIB.");
        }

        if (Status is not (
            PhotoStatus.NeedsReview
            or PhotoStatus.RunnerReported
            or PhotoStatus.Matched
            or PhotoStatus.ManualCorrected))
        {
            throw new DomainException("Chỉ ảnh cần review / bị report hoặc đã khớp mới được sửa BIB.");
        }

        var normalized = (bibsNormalized ?? [])
            .Select(b => (b ?? string.Empty).Trim().ToUpperInvariant())
            .Where(b => b.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (normalized.Count == 0)
        {
            throw new DomainException("Cần ít nhất 1 số BIB hợp lệ.");
        }

        _tags.Clear();
        foreach (var bib in normalized)
        {
            _tags.Add(PhotoTag.Create(Id, bib, 1.0, PhotoTagSource.Manual));
        }

        Status = PhotoStatus.ManualCorrected;
        DiscardReason = null;
        Touch();
    }

    /// <summary>
    /// Khôi phục ảnh bị loại nhầm (Discarded) về trạng thái Pending để OCR lại hoặc review thủ công.
    /// Ảnh bị gỡ theo yêu cầu quyền riêng tư của VĐV không được khôi phục tự do tại đây.
    /// </summary>
    public void RestoreFromDiscarded()
    {
        if (Status != PhotoStatus.Discarded)
        {
            throw new DomainException("Chỉ khôi phục được ảnh đang ở trạng thái Đã loại.");
        }

        if (string.Equals(DiscardReason, RemovalReason, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Ảnh đã gỡ theo yêu cầu VĐV — không thể khôi phục tại đây.");
        }

        _tags.Clear();
        Status = PhotoStatus.Pending;
        DiscardReason = null;
        OcrJobId = null;
        OcrStartedAtUtc = null;
        OcrCompletedAtUtc = null;
        OcrDurationMs = null;
        IsPublished = false;
        PublishedAtUtc = null;
        Touch();
    }

    public void MarkRunnerReported()
    {
        if (Status is not (PhotoStatus.Matched or PhotoStatus.ManualCorrected))
        {
            throw new DomainException("Chỉ ảnh đã khớp mới nhận khiếu nại runner.");
        }

        Status = PhotoStatus.RunnerReported;
        Touch();
    }

    public void RestoreAfterDisputeApproved()
    {
        if (Status != PhotoStatus.RunnerReported)
        {
            return;
        }

        Status = _tags.Any(t => t.Source == PhotoTagSource.Manual)
            ? PhotoStatus.ManualCorrected
            : PhotoStatus.Matched;
        Touch();
    }

    /// <summary>
    /// Photographer chấp nhận yêu cầu gỡ ảnh của VĐV: ẩn cả ảnh (bỏ publish, xoá tag, Discarded). File gốc vẫn giữ
    /// trong storage để đối chiếu; ảnh không còn trong tìm kiếm công khai.
    /// </summary>
    public void RemoveAtRunnerRequest()
    {
        if (Status != PhotoStatus.RunnerReported)
        {
            throw new DomainException("Ảnh không ở trạng thái chờ xử lý yêu cầu gỡ.");
        }

        _tags.Clear();
        Status = PhotoStatus.Discarded;
        DiscardReason = RemovalReason;
        IsPublished = false;
        PublishedAtUtc = null;
        Touch();
    }

    public const string RemovalReason = "runner_removal_request";

    public bool IsSearchable =>
        IsPublished
        && Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected;

    public bool CanPublish =>
        !IsPublished
        && Status is PhotoStatus.Matched or PhotoStatus.ManualCorrected;

    public void Publish()
    {
        if (Status is not (PhotoStatus.Matched or PhotoStatus.ManualCorrected))
        {
            throw new DomainException("Chỉ ảnh đã khớp (matched / đã sửa BIB) mới publish được.");
        }

        if (IsPublished)
        {
            return;
        }

        IsPublished = true;
        PublishedAtUtc = DateTime.UtcNow;
        Touch();
    }

    public void Unpublish()
    {
        if (!IsPublished)
        {
            return;
        }

        IsPublished = false;
        PublishedAtUtc = null;
        Touch();
    }

    private void ReplaceOcrTags(IReadOnlyList<(string Bib, double Confidence, string? BboxJson)> tags)
    {
        _tags.Clear();
        foreach (var t in tags)
        {
            _tags.Add(PhotoTag.Create(Id, t.Bib, t.Confidence, PhotoTagSource.Ocr, t.BboxJson));
        }
    }

    private void Touch() => UpdatedAtUtc = DateTime.UtcNow;
}
