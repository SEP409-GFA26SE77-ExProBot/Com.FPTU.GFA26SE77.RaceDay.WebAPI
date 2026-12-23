using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;

namespace RaceDay.Modules.Photo.Infrastructure.Ocr;

public sealed class PhotoOcrSettings : IPhotoOcrSettings, IPhotoOcrSettingsCache
{
    private readonly IConfiguration _configuration;
    private Snapshot _snapshot;

    public PhotoOcrSettings(IConfiguration configuration)
    {
        _configuration = configuration;
        var initialAuto = ParseDouble(configuration["Photo:Ocr:ThresholdAuto"], PhotoOcrConfig.DefaultThresholdAuto);
        var initialReview = ParseDouble(configuration["Photo:Ocr:ThresholdReviewMin"], PhotoOcrConfig.DefaultThresholdReviewMin);
        var initialWorkers = Math.Clamp(ParseInt(configuration["Photo:Ocr:WorkerMaxParallel"], PhotoOcrConfig.DefaultWorkerMaxParallel), 1, 8);

        _snapshot = new Snapshot(
            ThresholdAuto: initialAuto,
            ThresholdReviewMin: initialReview,
            WorkerMaxParallel: initialWorkers,
            Fusion: BibFusionParameters.Default);
    }

    public double ThresholdAuto => Volatile.Read(ref _snapshot).ThresholdAuto;

    public double ThresholdReviewMin => Volatile.Read(ref _snapshot).ThresholdReviewMin;

    public int WorkerMaxParallel => Volatile.Read(ref _snapshot).WorkerMaxParallel;

    public BibFusionParameters? CustomFusionParameters => Volatile.Read(ref _snapshot).Fusion;

    public int WorkerIdleDelaySeconds =>
        Math.Clamp(ParseInt(_configuration["Photo:Ocr:WorkerIdleDelaySeconds"], 5), 1, 60);

    public int WorkerBusyDelaySeconds =>
        Math.Clamp(ParseInt(_configuration["Photo:Ocr:WorkerBusyDelaySeconds"], 1), 0, 30);

    public void ApplySnapshot(PhotoOcrConfig config)
    {
        var next = new Snapshot(
            ThresholdAuto: config.ThresholdAuto,
            ThresholdReviewMin: config.ThresholdReviewMin,
            WorkerMaxParallel: Math.Clamp(config.WorkerMaxParallel, 1, 8),
            Fusion: new BibFusionParameters(
                WeightModel: config.WeightModel,
                WeightMatch: config.WeightMatch,
                MatchAutoMin: config.MatchAutoMin,
                MatchReviewMin: config.MatchReviewMin,
                AmbiguousPenalty: config.AmbiguousPenalty,
                AmbiguousDelta: config.AmbiguousDelta,
                ReportSoftCap: config.ReportSoftCap,
                MatchBoostMax: config.MatchBoostMax));

        Interlocked.Exchange(ref _snapshot, next);
    }

    private sealed record Snapshot(
        double ThresholdAuto,
        double ThresholdReviewMin,
        int WorkerMaxParallel,
        BibFusionParameters Fusion);

    private static double ParseDouble(string? value, double fallback)
        => double.TryParse(
            value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var d)
            ? d
            : fallback;

    private static int ParseInt(string? value, int fallback)
        => int.TryParse(value, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? n
            : fallback;
}
