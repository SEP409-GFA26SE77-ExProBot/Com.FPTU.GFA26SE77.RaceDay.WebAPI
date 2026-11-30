using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Disputes;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.UnitTests.Application;

public class PhotoRemovalRequestTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private readonly Guid _runnerId = Guid.NewGuid();
    private readonly Guid _photographerId = Guid.NewGuid();
    private readonly IPhotoAssetRepository _photos = Substitute.For<IPhotoAssetRepository>();
    private readonly IPhotoDisputeRepository _disputes = Substitute.For<IPhotoDisputeRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventStaffAccessQuery _staff = Substitute.For<IEventStaffAccessQuery>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly PhotoAsset _photo;

    public PhotoRemovalRequestTests()
    {
        _photo = PhotoAsset.CreatePending(EventId, Guid.NewGuid(), "https://cdn/a.jpg", null, "a.jpg", "image/jpeg", 10);
        _photo.ApplyOcrMatched([("1001", 0.99, null)]);
        _photo.Publish();
        _photos.GetByIdWithTagsAsync(_photo.Id, Arg.Any<CancellationToken>()).Returns(_photo);
        _staff.IsActivePhotographerAsync(EventId, _photographerId, Arg.Any<CancellationToken>()).Returns(true);
    }

    private async Task<PhotoDispute> Request(string? kind)
    {
        _user.UserId.Returns(_runnerId);
        PhotoDispute? saved = null;
        await _disputes.AddAsync(Arg.Do<PhotoDispute>(d => saved = d), Arg.Any<CancellationToken>());
        var dto = await new CreatePhotoDisputeCommandHandler(_photos, _disputes, Substitute.For<IPhotoUnitOfWork>(), _user)
            .Handle(new CreatePhotoDisputeCommand(_photo.Id, "Đây là ảnh của tôi, xin gỡ", kind), CancellationToken.None);
        Assert.Equal(kind == "removal" ? "removal" : "wrong-tag", dto.Kind);
        _disputes.GetByIdAsync(saved!.Id, Arg.Any<CancellationToken>()).Returns(saved);
        _user.UserId.Returns(_photographerId);
        return saved;
    }

    [Fact]
    public async Task ApprovedRemoval_HidesWholePhoto_AndAudits()
    {
        var dispute = await Request("removal");
        Assert.False(_photo.IsSearchable);

        await new ApproveDisputeCommandHandler(_disputes, _photos, Substitute.For<IPhotoUnitOfWork>(), _user, _staff, _bus)
            .Handle(new ApproveDisputeCommand(EventId, dispute.Id), CancellationToken.None);

        Assert.Equal(PhotoStatus.Discarded, _photo.Status);
        Assert.Equal(PhotoAsset.RemovalReason, _photo.DiscardReason);
        Assert.False(_photo.IsPublished);
        Assert.Empty(_photo.Tags);
        await _bus.Received(1).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e =>
            e.Action == "PhotoRemovedOnRequest" && e.ActorUserId == _photographerId && e.PayloadJson.Contains("1001")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectedRemoval_RestoresPhoto()
    {
        var dispute = await Request("removal");
        await new RejectDisputeCommandHandler(_disputes, _photos, Substitute.For<IPhotoUnitOfWork>(), _user, _staff, _bus)
            .Handle(new RejectDisputeCommand(EventId, dispute.Id, "Ảnh nhóm, không gỡ"), CancellationToken.None);

        Assert.Equal(PhotoStatus.Matched, _photo.Status);
        Assert.True(_photo.IsSearchable);
        await _bus.Received(1).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e => e.Action == "PhotoDisputeRejected"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ApprovedWrongTag_StillGoesToReviewQueue()
    {
        var dispute = await Request(null);
        await new ApproveDisputeCommandHandler(_disputes, _photos, Substitute.For<IPhotoUnitOfWork>(), _user, _staff, _bus)
            .Handle(new ApproveDisputeCommand(EventId, dispute.Id), CancellationToken.None);
        Assert.Equal(PhotoStatus.NeedsReview, _photo.Status);
    }

    [Fact]
    public async Task UnknownKind_IsRefused()
    {
        _user.UserId.Returns(_runnerId);
        await Assert.ThrowsAsync<DomainException>(() =>
            new CreatePhotoDisputeCommandHandler(_photos, _disputes, Substitute.For<IPhotoUnitOfWork>(), _user)
                .Handle(new CreatePhotoDisputeCommand(_photo.Id, "x", "delete"), CancellationToken.None));
    }

    [Fact]
    public async Task CorrectBib_IsAudited_WithPreviousTags()
    {
        await Request(null);
        _photo.ApplyOcrNeedsReview([("1001", 0.6, null)]);
        var roster = Substitute.For<IEventBibRosterQuery>();
        roster.GetConfirmedBibsAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventBibRosterSnapshot(EventId, "v1", ["1001", "1002"]));
        await new CorrectPhotoBibCommandHandler(_photos, Substitute.For<IPhotoUnitOfWork>(), _user, _staff, roster, _bus)
            .Handle(new CorrectPhotoBibCommand(EventId, _photo.Id, "1002"), CancellationToken.None);
        await _bus.Received(1).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e =>
            e.Action == "PhotoTagCorrected" && e.PayloadJson.Contains("1001") && e.PayloadJson.Contains("1002")),
            Arg.Any<CancellationToken>());
    }
}
