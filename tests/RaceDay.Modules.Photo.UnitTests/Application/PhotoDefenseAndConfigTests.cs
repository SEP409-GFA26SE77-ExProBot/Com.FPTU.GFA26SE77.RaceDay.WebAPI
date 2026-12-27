using NSubstitute;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.UnitTests.Application;

public class PhotoDefenseAndConfigTests
{
    private static readonly Guid EventId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid UserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid AdminId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public void PhotoOcrConfig_Rejects_Invalid_Threshold_And_Weight_Bounds()
    {
        var cfg = PhotoOcrConfig.CreateDefault();

        // ThresholdReviewMin >= ThresholdAuto -> fail
        Assert.Throws<DomainException>(() => cfg.ApplyUpdate(
            thresholdAuto: 0.80,
            thresholdReviewMin: 0.80,
            weightModel: 0.70,
            matchAutoMin: 0.95,
            matchReviewMin: 0.70,
            matchBoostMax: 0.04,
            ambiguousPenalty: 0.08,
            ambiguousDelta: 0.05,
            reportSoftCap: 0.95,
            workerMaxParallel: 3,
            actorUserId: AdminId));

        // ReportSoftCap > 0.99 -> fail (anti-100% overconfidence guard)
        Assert.Throws<DomainException>(() => cfg.ApplyUpdate(
            thresholdAuto: 0.85,
            thresholdReviewMin: 0.50,
            weightModel: 0.70,
            matchAutoMin: 0.95,
            matchReviewMin: 0.70,
            matchBoostMax: 0.04,
            ambiguousPenalty: 0.08,
            ambiguousDelta: 0.05,
            reportSoftCap: 1.00,
            workerMaxParallel: 3,
            actorUserId: AdminId));
    }

    [Fact]
    public async Task UpdateAndReset_OcrConfig_Persists_UpdatesCache_And_EmitsAudit()
    {
        var existing = PhotoOcrConfig.CreateDefault();
        var repo = Substitute.For<IPhotoOcrConfigRepository>();
        repo.GetSingletonAsync(Arg.Any<CancellationToken>()).Returns(existing);

        var uow = Substitute.For<IPhotoUnitOfWork>();
        var currentUser = Substitute.For<ICurrentUserAccessor>();
        currentUser.UserId.Returns(AdminId);
        var cache = Substitute.For<IPhotoOcrSettingsCache>();
        var bus = Substitute.For<IEventBus>();

        var updated = await new UpdatePhotoOcrConfigCommandHandler(repo, uow, currentUser, cache, bus)
            .Handle(new UpdatePhotoOcrConfigCommand(
                ThresholdAuto: 0.88,
                ThresholdReviewMin: 0.55,
                WeightModel: 0.75,
                MatchAutoMin: 0.96,
                MatchReviewMin: 0.72,
                MatchBoostMax: 0.03,
                AmbiguousPenalty: 0.10,
                AmbiguousDelta: 0.06,
                ReportSoftCap: 0.96,
                WorkerMaxParallel: 4), CancellationToken.None);

        Assert.Equal(0.88, updated.ThresholdAuto);
        Assert.Equal(0.25, updated.WeightMatch);
        Assert.Equal(4, updated.WorkerMaxParallel);
        cache.Received(1).ApplySnapshot(existing);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await bus.Received(1).PublishAsync(Arg.Any<IIntegrationEvent>(), Arg.Any<CancellationToken>());

        var reset = await new ResetPhotoOcrConfigCommandHandler(repo, uow, currentUser, cache, bus)
            .Handle(new ResetPhotoOcrConfigCommand(), CancellationToken.None);

        Assert.Equal(PhotoOcrConfig.DefaultThresholdAuto, reset.ThresholdAuto);
        Assert.Equal(PhotoOcrConfig.DefaultWeightModel, reset.WeightModel);
        Assert.Equal(PhotoOcrConfig.DefaultWorkerMaxParallel, reset.WorkerMaxParallel);
    }

    [Fact]
    public void BibConfidenceFusion_Respects_Custom_Dynamic_Parameters()
    {
        var custom = new BibFusionParameters(
            WeightModel: 0.80,
            WeightMatch: 0.20,
            MatchAutoMin: 0.95,
            MatchReviewMin: 0.70,
            AmbiguousPenalty: 0.12,
            AmbiguousDelta: 0.05,
            ReportSoftCap: 0.92,
            MatchBoostMax: 0.02);

        // 0.80*0.90 + 0.20*1.0 = 0.92, capped by model + 0.02 = 0.92
        var fusedClean = BibConfidenceFusion.Fuse(0.90, 1.0, ambiguous: false, custom);
        Assert.Equal(0.92, fusedClean);

        // Soft cap clamps 0.99 model to 0.92
        var fusedCapped = BibConfidenceFusion.Fuse(0.99, 1.0, ambiguous: false, custom);
        Assert.Equal(0.92, fusedCapped);

        // Ambiguous subtracts 0.12: 0.80*0.90 + 0.20*1.0 - 0.12 = 0.80
        var fusedAmb = BibConfidenceFusion.Fuse(0.90, 1.0, ambiguous: true, custom);
        Assert.Equal(0.80, fusedAmb);
    }

    [Fact]
    public void Published_Photo_Blocks_Direct_Bib_Edit_Until_Unpublished()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", "sha", "a.jpg", "image/jpeg", 1024);
        photo.ApplyOcrMatched([("30021", 0.91, null)]);
        photo.Publish();

        Assert.True(photo.IsPublished);
        Assert.Throws<DomainException>(() => photo.CorrectBibs(["30022"]));

        photo.Unpublish();
        Assert.False(photo.IsPublished);

        photo.CorrectBibs(["30022"]);
        Assert.Equal(PhotoStatus.ManualCorrected, photo.Status);
        Assert.Equal("30022", Assert.Single(photo.Tags).BibNormalized);
    }

    [Fact]
    public void Ocr_Timing_Remains_Immutable_After_Publish()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", "sha", "a.jpg", "image/jpeg", 1024);
        photo.MarkQueued();
        photo.MarkProcessing("job-1");
        photo.RecordOcrTiming(reportedLatencyMs: 2450);
        photo.ApplyOcrMatched([("30021", 0.92, null)]);
        var completedAt = photo.OcrCompletedAtUtc;

        photo.Publish();

        Assert.Equal(2450, photo.OcrDurationMs);
        Assert.Equal(completedAt, photo.OcrCompletedAtUtc);
    }

    [Fact]
    public async Task SearchPhotos_Supports_Multiple_Group_Bibs()
    {
        var p1 = PhotoAsset.CreatePending(EventId, UserId, "https://cdn/1.jpg", "s1", "1.jpg", "image/jpeg", 100);
        p1.ApplyOcrMatched([("30021", 0.94, null)]);
        p1.Publish();

        var p2 = PhotoAsset.CreatePending(EventId, UserId, "https://cdn/2.jpg", "s2", "2.jpg", "image/jpeg", 100);
        p2.ApplyOcrMatched([("30022", 0.91, null)]);
        p2.Publish();

        var repo = Substitute.For<IPhotoAssetRepository>();
        repo.CountSearchByEventAndBibsAsync(
                EventId,
                Arg.Is<IReadOnlyCollection<string>>(c => c.Count == 2 && c.Contains("30021") && c.Contains("30022")),
                Arg.Any<CancellationToken>())
            .Returns(2);
        repo.SearchByEventAndBibsAsync(
                EventId,
                Arg.Is<IReadOnlyCollection<string>>(c => c.Count == 2 && c.Contains("30021") && c.Contains("30022")),
                0,
                50,
                Arg.Any<CancellationToken>())
            .Returns([p1, p2]);

        var res = await new SearchPhotosQueryHandler(repo)
            .Handle(new SearchPhotosQuery(EventId, null, 1, 50, ["30021, 30022"]), CancellationToken.None);

        Assert.Equal(2, res.Total);
        Assert.Equal(2, res.Items.Count);
    }
}
