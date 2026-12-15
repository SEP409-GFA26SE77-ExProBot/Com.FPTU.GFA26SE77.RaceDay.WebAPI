using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Disputes;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.UnitTests.Application;

public class OcrResultAndSearchTests
{
    private static readonly Guid EventId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid UserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static IPhotoOcrSettings CreateSettings(double auto = 0.85, double review = 0.50)
    {
        var s = Substitute.For<IPhotoOcrSettings>();
        s.ThresholdAuto.Returns(auto);
        s.ThresholdReviewMin.Returns(review);
        return s;
    }

    [Fact]
    public async Task Ocr_HighConf_Roster_Matched_Drops_Noise()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.MarkQueued();
        photo.MarkProcessing();

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ReloadForOcrApplyAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);

        var roster = Substitute.For<IEventBibRosterQuery>();
        roster.GetConfirmedBibsAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventBibRosterSnapshot(EventId, "v1", ["A0042"]));

        var uow = Substitute.For<IPhotoUnitOfWork>();
        await new ApplyOcrResultCommandHandler(photos, uow, roster, CreateSettings()).Handle(
            new ApplyOcrResultCommand(photo.Id, "needs_review", [
                new OcrResultTagDto("A0042", 0.98),
                new OcrResultTagDto("ZZ99", 0.99),
                new OcrResultTagDto("2026", 0.90)
            ]),
            CancellationToken.None);

        Assert.Equal(PhotoStatus.Matched, photo.Status);
        Assert.Single(photo.Tags);
        Assert.Equal("A0042", photo.Tags.First().BibNormalized);
    }

    [Fact]
    public async Task Ocr_MidConf_Roster_NeedsReview()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.MarkQueued();
        photo.MarkProcessing();

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ReloadForOcrApplyAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);

        var roster = Substitute.For<IEventBibRosterQuery>();
        roster.GetConfirmedBibsAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventBibRosterSnapshot(EventId, "v1", ["50001"]));

        await new ApplyOcrResultCommandHandler(
                photos,
                Substitute.For<IPhotoUnitOfWork>(),
                roster,
                CreateSettings())
            .Handle(new ApplyOcrResultCommand(photo.Id, "needs_review", [
                new OcrResultTagDto("50001", 0.72)
            ]), CancellationToken.None);

        // weighted 0.804 but match boost capped at model+0.04 → 0.76 < auto 0.85 → review
        Assert.Equal(PhotoStatus.NeedsReview, photo.Status);
        Assert.Equal("50001", photo.Tags.First().BibNormalized);
        Assert.InRange(photo.Tags.First().Confidence, 0.75, 0.77);
    }

    [Fact]
    public async Task Ocr_Partial_Suffix_NeedsReview_Not_Matched()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.MarkQueued();
        photo.MarkProcessing();

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ReloadForOcrApplyAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);

        var roster = Substitute.For<IEventBibRosterQuery>();
        roster.GetConfirmedBibsAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventBibRosterSnapshot(EventId, "v1", ["50001"]));

        await new ApplyOcrResultCommandHandler(
                photos,
                Substitute.For<IPhotoUnitOfWork>(),
                roster,
                CreateSettings())
            .Handle(new ApplyOcrResultCommand(photo.Id, "auto_tagged", [
                new OcrResultTagDto("0001", 0.95)
            ]), CancellationToken.None);

        Assert.Equal(PhotoStatus.NeedsReview, photo.Status);
        Assert.Equal("50001", photo.Tags.First().BibNormalized);
        Assert.True(photo.Tags.First().Confidence < 0.95);
    }

    [Fact]
    public async Task Ocr_NoBib_Discards()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ReloadForOcrApplyAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);

        await new ApplyOcrResultCommandHandler(
                photos,
                Substitute.For<IPhotoUnitOfWork>(),
                Substitute.For<IEventBibRosterQuery>(),
                CreateSettings())
            .Handle(new ApplyOcrResultCommand(photo.Id, "no_bib", []), CancellationToken.None);

        Assert.Equal(PhotoStatus.Discarded, photo.Status);
    }

    [Fact]
    public async Task Ocr_Only_Noise_Outside_Roster_Discards()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.MarkQueued();
        photo.MarkProcessing();

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ReloadForOcrApplyAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);

        var roster = Substitute.For<IEventBibRosterQuery>();
        roster.GetConfirmedBibsAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventBibRosterSnapshot(EventId, "v1", ["50001"]));

        await new ApplyOcrResultCommandHandler(
                photos,
                Substitute.For<IPhotoUnitOfWork>(),
                roster,
                CreateSettings())
            .Handle(new ApplyOcrResultCommand(photo.Id, "needs_review", [
                new OcrResultTagDto("992", 0.99),
                new OcrResultTagDto("60389", 0.99),
                new OcrResultTagDto("0992", 0.99)
            ]), CancellationToken.None);

        Assert.Equal(PhotoStatus.Discarded, photo.Status);
        Assert.Equal("bib_not_in_roster", photo.DiscardReason);
        Assert.Empty(photo.Tags);
    }

    [Fact]
    public async Task Search_Is_Public_Without_Login()
    {
        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.CountSearchByEventAndBibAsync(EventId, "A1", Arg.Any<CancellationToken>()).Returns(0);
        photos.SearchByEventAndBibAsync(EventId, "A1", 0, 50, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<PhotoAsset>());

        var result = await new SearchPhotosQueryHandler(photos)
            .Handle(new SearchPhotosQuery(EventId, " a1 "), CancellationToken.None);

        Assert.Equal(0, result.Total);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task CreateDispute_Forwards_Copy_To_Organizer()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.ApplyOcrMatched([("A1", 1, null)]);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);
        var forwarder = Substitute.For<IPhotoComplaintForwarder>();

        await new CreatePhotoDisputeCommandHandler(
                photos, Substitute.For<IPhotoDisputeRepository>(), Substitute.For<IPhotoUnitOfWork>(), current, forwarder)
            .Handle(new CreatePhotoDisputeCommand(photo.Id, "Sai người", "removal"), CancellationToken.None);

        await forwarder.Received(1).ForwardAsync(
            Arg.Is<PhotoComplaintForward>(f =>
                f.EventId == EventId && f.ReporterUserId == UserId && f.PhotoId == photo.Id
                && f.Kind == "removal" && f.Reason == "Sai người" && f.PhotoBibs.Contains("A1")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDispute_Still_Saves_When_Organizer_Copy_Fails()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.ApplyOcrMatched([("A1", 1, null)]);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);
        var forwarder = Substitute.For<IPhotoComplaintForwarder>();
        forwarder.ForwardAsync(Arg.Any<PhotoComplaintForward>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("db down")));

        var dto = await new CreatePhotoDisputeCommandHandler(
                photos, Substitute.For<IPhotoDisputeRepository>(), Substitute.For<IPhotoUnitOfWork>(), current, forwarder)
            .Handle(new CreatePhotoDisputeCommand(photo.Id, "Sai người"), CancellationToken.None);

        Assert.Equal("open", dto.Status);
    }

    [Fact]
    public async Task CreateDispute_Marks_RunnerReported()
    {
        var photo = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        photo.ApplyOcrMatched([("A1", 1, null)]);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(photo.Id, Arg.Any<CancellationToken>()).Returns(photo);
        var disputes = Substitute.For<IPhotoDisputeRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(UserId);

        var dto = await new CreatePhotoDisputeCommandHandler(
                photos, disputes, Substitute.For<IPhotoUnitOfWork>(), current)
            .Handle(new CreatePhotoDisputeCommand(photo.Id, "Sai người"), CancellationToken.None);

        Assert.Equal(PhotoStatus.RunnerReported, photo.Status);
        Assert.Equal("open", dto.Status);
        await disputes.Received(1).AddAsync(Arg.Any<PhotoDispute>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PublicShare_Returns_Data_Only_When_Published_And_Searchable()
    {
        var published = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/pub.jpg", null, "pub.jpg", "image/jpeg", 10);
        published.ApplyOcrMatched([("50001", 0.99, null)]);
        published.Publish();

        var unpublished = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/unpub.jpg", null, "unpub.jpg", "image/jpeg", 10);
        unpublished.ApplyOcrMatched([("50002", 0.99, null)]);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(published.Id, Arg.Any<CancellationToken>()).Returns(published);
        photos.GetByIdWithTagsAsync(unpublished.Id, Arg.Any<CancellationToken>()).Returns(unpublished);

        var handler = new GetPublicPhotoShareQueryHandler(photos);

        var ok = await handler.Handle(new GetPublicPhotoShareQuery(published.Id), CancellationToken.None);
        Assert.NotNull(ok);
        Assert.Equal(published.Url, ok.Url);
        Assert.Equal(["50001"], ok.Bibs);

        var hidden = await handler.Handle(new GetPublicPhotoShareQuery(unpublished.Id), CancellationToken.None);
        Assert.Null(hidden);
    }

    [Fact]
    public async Task PublicDetailAndDownload_OnlyAllow_PublishedSearchablePhotos()
    {
        var published = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/pub.jpg", null, "pub.jpg", "image/jpeg", 10);
        published.ApplyOcrMatched([("50001", 0.99, null)]);
        published.Publish();

        var reported = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/rep.jpg", null, "rep.jpg", "image/jpeg", 10);
        reported.ApplyOcrMatched([("50002", 0.99, null)]);
        reported.Publish();
        reported.MarkRunnerReported();

        var unpublished = PhotoAsset.CreatePending(
            EventId, UserId, "https://cdn/unpub.jpg", null, "unpub.jpg", "image/jpeg", 10);
        unpublished.ApplyOcrMatched([("50003", 0.99, null)]);

        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.GetByIdWithTagsAsync(published.Id, Arg.Any<CancellationToken>()).Returns(published);
        photos.GetByIdWithTagsAsync(reported.Id, Arg.Any<CancellationToken>()).Returns(reported);
        photos.GetByIdWithTagsAsync(unpublished.Id, Arg.Any<CancellationToken>()).Returns(unpublished);

        var fetcher = Substitute.For<IPhotoContentFetcher>();
        fetcher.FetchAsync(published.Url, Arg.Any<CancellationToken>())
            .Returns(new PhotoContentBytes(new byte[] { 1, 2, 3 }, "image/jpeg"));

        var detailHandler = new GetPhotoDetailQueryHandler(photos);
        var downloadHandler = new DownloadPhotoQueryHandler(photos, fetcher);

        var detail = await detailHandler.Handle(new GetPhotoDetailQuery(published.Id), CancellationToken.None);
        Assert.Equal(published.Id, detail.Id);
        Assert.Equal("50001", Assert.Single(detail.Tags).Bib);

        var file = await downloadHandler.Handle(new DownloadPhotoQuery(published.Id), CancellationToken.None);
        Assert.Equal([1, 2, 3], file.Content);
        Assert.Equal("raceday-bib-50001.jpg", file.FileName);

        await Assert.ThrowsAsync<DomainException>(() =>
            detailHandler.Handle(new GetPhotoDetailQuery(reported.Id), CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            detailHandler.Handle(new GetPhotoDetailQuery(unpublished.Id), CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            downloadHandler.Handle(new DownloadPhotoQuery(reported.Id), CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            downloadHandler.Handle(new DownloadPhotoQuery(unpublished.Id), CancellationToken.None));
    }

    [Fact]
    public async Task PublicEventIds_Returns_Events_With_Published_Photos()
    {
        var eventA = Guid.NewGuid();
        var eventB = Guid.NewGuid();
        var photos = Substitute.For<IPhotoAssetRepository>();
        photos.ListSearchableEventIdsAsync(Arg.Any<CancellationToken>())
            .Returns(new[] { eventA, eventB });

        var result = await new GetPublicPhotoEventIdsQueryHandler(photos)
            .Handle(new GetPublicPhotoEventIdsQuery(), CancellationToken.None);

        Assert.Equal([eventA, eventB], result);
    }
}
