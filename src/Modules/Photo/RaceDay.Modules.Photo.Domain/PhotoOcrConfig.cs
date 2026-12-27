using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Domain;

/// <summary>
/// Cấu hình động toàn hệ thống cho pipeline AI Photo OCR &amp; Roster Confidence Fusion.
/// Chỉ quản trị viên hệ thống (Role ADMIN) được phép cập nhật để đảm bảo tính khách quan,
/// tránh việc Photographer tự hạ ngưỡng confidence nhằm bỏ qua bước hậu kiểm thủ công.
/// </summary>
public sealed class PhotoOcrConfig : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000c70");

    public const double DefaultThresholdAuto = 0.85;
    public const double DefaultThresholdReviewMin = 0.50;
    public const double DefaultWeightModel = 0.70;
    public const double DefaultWeightMatch = 0.30;
    public const double DefaultMatchAutoMin = 0.95;
    public const double DefaultMatchReviewMin = 0.70;
    public const double DefaultMatchBoostMax = 0.04;
    public const double DefaultAmbiguousPenalty = 0.08;
    public const double DefaultAmbiguousDelta = 0.05;
    public const double DefaultReportSoftCap = 0.95;
    public const int DefaultWorkerMaxParallel = 3;

    public double ThresholdAuto { get; private set; }
    public double ThresholdReviewMin { get; private set; }
    public double WeightModel { get; private set; }
    public double WeightMatch { get; private set; }
    public double MatchAutoMin { get; private set; }
    public double MatchReviewMin { get; private set; }
    public double MatchBoostMax { get; private set; }
    public double AmbiguousPenalty { get; private set; }
    public double AmbiguousDelta { get; private set; }
    public double ReportSoftCap { get; private set; }
    public int WorkerMaxParallel { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    private PhotoOcrConfig()
    {
    }

    public static PhotoOcrConfig CreateDefault(
        double? initialThresholdAuto = null,
        double? initialThresholdReviewMin = null,
        int? initialWorkerMaxParallel = null)
    {
        var cfg = new PhotoOcrConfig
        {
            Id = SingletonId
        };

        var auto = initialThresholdAuto is >= 0.50 and <= 0.99
            ? initialThresholdAuto.Value
            : DefaultThresholdAuto;
        var review = initialThresholdReviewMin is >= 0.30 && initialThresholdReviewMin.Value < auto
            ? initialThresholdReviewMin.Value
            : DefaultThresholdReviewMin;
        var softCap = Math.Max(DefaultReportSoftCap, auto);
        var workers = Math.Clamp(initialWorkerMaxParallel ?? DefaultWorkerMaxParallel, 1, 8);

        cfg.ApplyUpdate(
            thresholdAuto: auto,
            thresholdReviewMin: review,
            weightModel: DefaultWeightModel,
            matchAutoMin: DefaultMatchAutoMin,
            matchReviewMin: DefaultMatchReviewMin,
            matchBoostMax: DefaultMatchBoostMax,
            ambiguousPenalty: DefaultAmbiguousPenalty,
            ambiguousDelta: DefaultAmbiguousDelta,
            reportSoftCap: softCap,
            workerMaxParallel: workers,
            actorUserId: null);

        return cfg;
    }

    public void ApplyUpdate(
        double thresholdAuto,
        double thresholdReviewMin,
        double weightModel,
        double matchAutoMin,
        double matchReviewMin,
        double matchBoostMax,
        double ambiguousPenalty,
        double ambiguousDelta,
        double reportSoftCap,
        int workerMaxParallel,
        Guid? actorUserId)
    {
        if (double.IsNaN(thresholdAuto) || double.IsNaN(thresholdReviewMin) || double.IsNaN(weightModel)
            || double.IsNaN(matchAutoMin) || double.IsNaN(matchReviewMin) || double.IsNaN(matchBoostMax)
            || double.IsNaN(ambiguousPenalty) || double.IsNaN(ambiguousDelta) || double.IsNaN(reportSoftCap))
        {
            throw new DomainException("Thông số cấu hình OCR không hợp lệ.");
        }

        thresholdAuto = Math.Round(thresholdAuto, 4);
        thresholdReviewMin = Math.Round(thresholdReviewMin, 4);
        weightModel = Math.Round(weightModel, 4);
        matchAutoMin = Math.Round(matchAutoMin, 4);
        matchReviewMin = Math.Round(matchReviewMin, 4);
        matchBoostMax = Math.Round(matchBoostMax, 4);
        ambiguousPenalty = Math.Round(ambiguousPenalty, 4);
        ambiguousDelta = Math.Round(ambiguousDelta, 4);
        reportSoftCap = Math.Round(reportSoftCap, 4);

        if (thresholdReviewMin < 0.30 || thresholdReviewMin >= thresholdAuto)
        {
            throw new DomainException(
                "Ngưỡng cần duyệt tối thiểu (ThresholdReviewMin) phải từ 0.30 và nhỏ hơn ngưỡng khớp tự động (ThresholdAuto).");
        }

        if (reportSoftCap < thresholdAuto || reportSoftCap > 0.99)
        {
            throw new DomainException(
                "Trần tin cậy báo cáo (ReportSoftCap) phải lớn hơn hoặc bằng ThresholdAuto và không vượt quá 0.99 (tránh overconfidence 100% giả tạo của mạng nơ-ron).");
        }

        if (weightModel < 0.50 || weightModel > 0.90)
        {
            throw new DomainException(
                "Trọng số mô hình thị giác (WeightModel) phải nằm trong khoảng [0.50, 0.90].");
        }

        if (matchReviewMin < 0.50 || matchReviewMin >= matchAutoMin || matchAutoMin > 1.0)
        {
            throw new DomainException(
                "Ngưỡng đối soát Roster cần duyệt (MatchReviewMin) phải từ 0.50 và nhỏ hơn ngưỡng khớp tự động (MatchAutoMin ≤ 1.0).");
        }

        if (matchBoostMax < 0.0 || matchBoostMax > 0.15)
        {
            throw new DomainException(
                "Biên cộng tối đa từ Roster (MatchBoostMax) phải nằm trong khoảng [0.00, 0.15].");
        }

        if (ambiguousPenalty < 0.01 || ambiguousPenalty > 0.30)
        {
            throw new DomainException(
                "Mức phạt nhập nhằng nhiều BIB gần giống (AmbiguousPenalty) phải nằm trong khoảng [0.01, 0.30].");
        }

        if (ambiguousDelta < 0.01 || ambiguousDelta > 0.20)
        {
            throw new DomainException(
                "Khoảng cách phát hiện nhập nhằng (AmbiguousDelta) phải nằm trong khoảng [0.01, 0.20].");
        }

        if (workerMaxParallel < 1 || workerMaxParallel > 8)
        {
            throw new DomainException(
                "Số luồng xử lý OCR song song (WorkerMaxParallel) phải nằm trong khoảng từ 1 đến 8.");
        }

        ThresholdAuto = thresholdAuto;
        ThresholdReviewMin = thresholdReviewMin;
        WeightModel = weightModel;
        WeightMatch = Math.Round(1.0 - weightModel, 4);
        MatchAutoMin = matchAutoMin;
        MatchReviewMin = matchReviewMin;
        MatchBoostMax = matchBoostMax;
        AmbiguousPenalty = ambiguousPenalty;
        AmbiguousDelta = ambiguousDelta;
        ReportSoftCap = reportSoftCap;
        WorkerMaxParallel = workerMaxParallel;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void ResetToDefaults(Guid? actorUserId) =>
        ApplyUpdate(
            thresholdAuto: DefaultThresholdAuto,
            thresholdReviewMin: DefaultThresholdReviewMin,
            weightModel: DefaultWeightModel,
            matchAutoMin: DefaultMatchAutoMin,
            matchReviewMin: DefaultMatchReviewMin,
            matchBoostMax: DefaultMatchBoostMax,
            ambiguousPenalty: DefaultAmbiguousPenalty,
            ambiguousDelta: DefaultAmbiguousDelta,
            reportSoftCap: DefaultReportSoftCap,
            workerMaxParallel: DefaultWorkerMaxParallel,
            actorUserId: actorUserId);
}
