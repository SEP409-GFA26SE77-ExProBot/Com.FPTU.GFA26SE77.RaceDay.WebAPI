using System.Text;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.UnitTests.Application;

public class PhotographerAuthAndUploadTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task BulkUpload_Denies_When_Not_Active_Photographer_Of_Event()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(false);

        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var handler = new BulkUploadPhotosCommandHandler(
            Substitute.For<IPhotoAssetRepository>(),
            Substitute.For<IPhotoUnitOfWork>(),
            current,
            staff,
            Substitute.For<IFileStorage>());

        var bytes = Encoding.UTF8.GetBytes("fake-jpeg");
        await using var stream = new MemoryStream(bytes);
        var cmd = new BulkUploadPhotosCommand(EventId, [
            new BulkUploadPhotoFile(stream, "a.jpg", "image/jpeg", bytes.Length)
        ]);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(cmd, CancellationToken.None));

        Assert.Contains("photographer Active", ex.Message, StringComparison.OrdinalIgnoreCase);
        await staff.Received(1).IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BulkUpload_Creates_Pending_When_Photographer_Of_Event()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);

        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ExistsShaAsync(EventId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var storage = Substitute.For<IFileStorage>();
        storage.UploadAsync(
                Arg.Any<Stream>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(new StoredFile("a.jpg", "https://cdn/a.jpg", "image/jpeg", 12));

        PhotoAsset? added = null;
        photos.AddAsync(Arg.Do<PhotoAsset>(p => added = p), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var uow = Substitute.For<IPhotoUnitOfWork>();
        var handler = new BulkUploadPhotosCommandHandler(photos, uow, current, staff, storage);

        var bytes = Encoding.UTF8.GetBytes("fake-jpeg-bytes");
        await using var stream = new MemoryStream(bytes);
        var result = await handler.Handle(
            new BulkUploadPhotosCommand(EventId, [
                new BulkUploadPhotoFile(stream, "a.jpg", "image/jpeg", bytes.Length)
            ]),
            CancellationToken.None);

        Assert.Equal(1, result.Accepted);
        Assert.NotNull(added);
        Assert.Equal(PhotoStatus.Pending, added!.Status);
        Assert.Equal("https://cdn/a.jpg", added.Url);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Process_Queues_Pending_Photos()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", "abc", "a.jpg", "image/jpeg", 10);
        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ListPendingForProcessAsync(EventId, 500, Arg.Any<CancellationToken>())
            .Returns([photo]);

        var uow = Substitute.For<IPhotoUnitOfWork>();
        var result = await new ProcessPendingPhotosCommandHandler(photos, uow, current, staff)
            .Handle(new ProcessPendingPhotosCommand(EventId), CancellationToken.None);

        Assert.Equal(1, result.QueuedCount);
        Assert.Equal(PhotoStatus.Queued, photo.Status);
    }

    [Fact]
    public async Task Jwt_Photographer_Role_Alone_Is_Not_Enough_Without_Staff_Row()
    {
        // Guard is staff query only — no JWT role check in handler.
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(false);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        await Assert.ThrowsAsync<DomainException>(() =>
            BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
                EventId, UserId, staff, CancellationToken.None));
    }

    [Fact]
    public async Task Process_ModeFailed_And_ReclaimStuck_Retries_Without_Touching_Discarded()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var failed = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/f.jpg", "sha1", "f.jpg", "image/jpeg", 10);
        failed.MarkFailed("ocr_timeout");

        var stuck = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/s.jpg", "sha2", "s.jpg", "image/jpeg", 10);
        stuck.MarkProcessing("job-old");

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ListFailedForProcessAsync(EventId, 500, Arg.Any<CancellationToken>())
            .Returns([failed]);
        photos.ListStuckProcessingByEventAsync(EventId, Arg.Any<TimeSpan>(), 200, Arg.Any<CancellationToken>())
            .Returns([stuck]);

        var uow = Substitute.For<IPhotoUnitOfWork>();
        var result = await new ProcessPendingPhotosCommandHandler(photos, uow, current, staff)
            .Handle(new ProcessPendingPhotosCommand(EventId, Mode: "failed", ReclaimStuck: true), CancellationToken.None);

        Assert.Equal(2, result.QueuedCount);
        Assert.Equal(1, result.FailedRetriedCount);
        Assert.Equal(1, result.ReclaimedStuckCount);
        Assert.Equal(PhotoStatus.Queued, failed.Status);
        Assert.Equal(PhotoStatus.Queued, stuck.Status);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Analytics_Query_Returns_Telemetry_From_Repository_Snapshot()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var ocrSettings = Substitute.For<IPhotoOcrSettings>();
        ocrSettings.ThresholdAuto.Returns(0.85);
        ocrSettings.ThresholdReviewMin.Returns(0.55);
        ocrSettings.WorkerMaxParallel.Returns(2);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetEventAnalyticsSnapshotAsync(EventId, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new PhotoAnalyticsSnapshot(
                TotalPhotos: 100,
                Pending: 5,
                Queued: 3,
                Processing: 2,
                StuckProcessing: 1,
                Failed: 4,
                Matched: 60,
                ManualCorrected: 10,
                NeedsReview: 6,
                RunnerReported: 1,
                Discarded: 9,
                ReadyToPublish: 20,
                Published: 50,
                OpenDisputes: 2,
                ApprovedDisputes: 3,
                RejectedDisputes: 1,
                OpenWrongTagDisputes: 1,
                OpenRemovalDisputes: 1,
                TotalStorageBytes: 120_000_000,
                AvgSizeBytes: 1_200_000,
                AvgProcessingSeconds: 1.85,
                P50ProcessingSeconds: 1.4,
                P95ProcessingSeconds: 4.2,
                AvgOcrConfidence: 0.912,
                OcrTagCount: 80,
                ManualTagCount: 10,
                LastHourProcessed: 42,
                Last24HoursProcessed: 86,
                ConfidenceHistogram: [("gte_95", "≥ 95%", 50)],
                HourlyThroughput: [("10:00", 40, 4, 2, 1)],
                ZoneBreakdown: [("Vạch đích", 60, 48, 40, 3, 2, 4)],
                TopDiscardReasons: [("no_bib", 5)]));

        var dto = await new GetPhotoAnalyticsQueryHandler(photos, current, staff, ocrSettings)
            .Handle(new GetPhotoAnalyticsQuery(EventId), CancellationToken.None);

        Assert.Equal(100, dto.TotalPhotos);
        Assert.Equal(4, dto.Failed);
        Assert.Equal(1, dto.StuckProcessing);
        Assert.Equal(4.2, dto.P95ProcessingSeconds);
        Assert.Equal(2, dto.WorkerMaxParallel);
        Assert.Single(dto.ZoneBreakdown);
    }

    [Fact]
    public async Task Unpublish_Hides_Published_Photos()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var p1 = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/1.jpg", "s1", "1.jpg", "image/jpeg", 10);
        p1.ApplyOcrMatched([("A1", 0.99, null)]);
        p1.Publish();

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(p1.Id, Arg.Any<CancellationToken>()).Returns(p1);
        var uow = Substitute.For<IPhotoUnitOfWork>();

        var result = await new UnpublishPhotosCommandHandler(photos, uow, current, staff)
            .Handle(new UnpublishPhotosCommand(EventId, [p1.Id]), CancellationToken.None);

        Assert.Equal(1, result.UnpublishedCount);
        Assert.False(p1.IsPublished);
        Assert.False(p1.IsSearchable);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_Command_Recovers_Discarded_Photo_And_Audits()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var p1 = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/1.jpg", "s1", "1.jpg", "image/jpeg", 10);
        p1.Discard("photographer_reject");

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(p1.Id, Arg.Any<CancellationToken>()).Returns(p1);
        var uow = Substitute.For<IPhotoUnitOfWork>();

        var dto = await new RestorePhotoCommandHandler(photos, uow, current, staff)
            .Handle(new RestorePhotoCommand(EventId, p1.Id), CancellationToken.None);

        Assert.Equal("pending", dto.Status);
        Assert.Equal(PhotoStatus.Pending, p1.Status);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Analytics_Query_Forwards_Window_And_Maps_DailyThroughput()
    {
        var staff = Substitute.For<IEventStaffAccessQuery>();
        staff.IsActivePhotographerAsync(EventId, UserId, Arg.Any<CancellationToken>()).Returns(true);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);
        var ocrSettings = Substitute.For<IPhotoOcrSettings>();

        var date = new DateOnly(2026, 12, 3);
        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetEventAnalyticsSnapshotAsync(
                EventId,
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>(),
                "7d",
                date)
            .Returns(new PhotoAnalyticsSnapshot(
                TotalPhotos: 50,
                Pending: 0, Queued: 0, Processing: 0, StuckProcessing: 0, Failed: 1,
                Matched: 40, ManualCorrected: 2, NeedsReview: 3, RunnerReported: 0, Discarded: 4,
                ReadyToPublish: 10, Published: 32,
                OpenDisputes: 0, ApprovedDisputes: 0, RejectedDisputes: 0, OpenWrongTagDisputes: 0, OpenRemovalDisputes: 0,
                TotalStorageBytes: 10_000_000, AvgSizeBytes: 200_000,
                AvgProcessingSeconds: 1.5, P50ProcessingSeconds: 1.2, P95ProcessingSeconds: 3.1,
                AvgOcrConfidence: 0.94, OcrTagCount: 40, ManualTagCount: 2,
                LastHourProcessed: 12, Last24HoursProcessed: 50,
                ConfidenceHistogram: [], HourlyThroughput: [], ZoneBreakdown: [], TopDiscardReasons: [],
                Window: "date",
                SelectedDate: "2026-12-03",
                DailyThroughput: [("2026-12-03", "03/12", 42, 3, 4, 1)],
                AvailableDates: [("2026-12-03", "03/12/2026", 50)]));

        var dto = await new GetPhotoAnalyticsQueryHandler(photos, current, staff, ocrSettings)
            .Handle(new GetPhotoAnalyticsQuery(EventId, "7d", date), CancellationToken.None);

        Assert.Equal("date", dto.Window);
        Assert.Equal("2026-12-03", dto.SelectedDate);
        Assert.Single(dto.DailyThroughput!);
        Assert.Equal("03/12", dto.DailyThroughput![0].Label);
        Assert.Single(dto.AvailableDates!);
    }
}
