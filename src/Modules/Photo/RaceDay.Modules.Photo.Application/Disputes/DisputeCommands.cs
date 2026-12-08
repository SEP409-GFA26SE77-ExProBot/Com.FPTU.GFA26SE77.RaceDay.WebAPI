using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Photos;
using RaceDay.Modules.Photo.Domain;
using System.Text.Json;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Application.Disputes;

public sealed record PhotoDisputeDto(
    Guid Id,
    Guid PhotoId,
    Guid EventId,
    Guid ReporterUserId,
    string Reason,
    string Status,
    string? ReviewNote,
    DateTime CreatedAtUtc,
    DateTime? ReviewedAtUtc,
    /// <summary>"wrong-tag" (gắn sai BIB) hoặc "removal" (yêu cầu gỡ ảnh).</summary>
    string Kind = "wrong-tag",
    string? PhotoUrl = null);

public sealed record MyPhotoDisputesPagedDto(
    IReadOnlyList<PhotoDisputeDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int OpenCount);

public static class DisputeDtoMapper
{
    public static string ToApi(PhotoDisputeStatus s) => s switch
    {
        PhotoDisputeStatus.Open => "open",
        PhotoDisputeStatus.Approved => "approved",
        PhotoDisputeStatus.Rejected => "rejected",
        _ => s.ToString().ToLowerInvariant()
    };

    public static string ToApi(PhotoDisputeKind k) => k == PhotoDisputeKind.Removal ? "removal" : "wrong-tag";

    public static PhotoDisputeKind ParseKind(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "" or "wrong-tag" or "wrongtag" => PhotoDisputeKind.WrongTag,
        "removal" => PhotoDisputeKind.Removal,
        _ => throw new DomainException("Loại khiếu nại ảnh phải là wrong-tag hoặc removal.")
    };

    public static PhotoDisputeDto ToDto(PhotoDispute d, string? photoUrl = null) => new(
        d.Id,
        d.PhotoId,
        d.EventId,
        d.ReporterUserId,
        d.Reason,
        ToApi(d.Status),
        d.ReviewNote,
        d.CreatedAtUtc,
        d.ReviewedAtUtc,
        ToApi(d.Kind),
        photoUrl);
}

internal static class PhotoAudit
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Task PublishAsync(IEventBus? bus, string action, Guid actorUserId, string resourceType, Guid resourceId,
        object details, CancellationToken cancellationToken)
        => bus is null
            ? Task.CompletedTask
            : bus.PublishAsync(new AuditRecordIntegrationEvent(action, actorUserId, resourceType, resourceId.ToString(),
                JsonSerializer.Serialize(details, Json)), cancellationToken);
}

/// <param name="Kind">"wrong-tag" (mặc định) hoặc "removal".</param>
public sealed record CreatePhotoDisputeCommand(
    Guid PhotoId,
    string Reason,
    string? Kind = null) : IRequest<PhotoDisputeDto>;

public sealed class CreatePhotoDisputeCommandValidator : AbstractValidator<CreatePhotoDisputeCommand>
{
    public CreatePhotoDisputeCommandValidator()
    {
        RuleFor(x => x.PhotoId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}

public sealed class CreatePhotoDisputeCommandHandler(
    IPhotoAssetRepository photos,
    IPhotoDisputeRepository disputes,
    IPhotoUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IPhotoComplaintForwarder? organizerForwarder = null,
    ILogger<CreatePhotoDisputeCommandHandler>? logger = null) : IRequestHandler<CreatePhotoDisputeCommand, PhotoDisputeDto>
{
    public async Task<PhotoDisputeDto> Handle(
        CreatePhotoDisputeCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var photo = await photos.GetByIdWithTagsAsync(request.PhotoId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy ảnh.");

        photo.MarkRunnerReported();
        photos.Update(photo);

        var dispute = PhotoDispute.Open(photo.Id, photo.EventId, userId, request.Reason, DisputeDtoMapper.ParseKind(request.Kind));
        await disputes.AddAsync(dispute, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Gửi bản sao cho BTC (khiếu nại danh mục "photo"). Khiếu nại ảnh đã lưu cho photographer,
        // nên lỗi ở bước này chỉ ghi log, không làm hỏng yêu cầu của VĐV.
        if (organizerForwarder is not null)
        {
            try
            {
                await organizerForwarder.ForwardAsync(new PhotoComplaintForward(
                    photo.EventId,
                    userId,
                    photo.Id,
                    dispute.Id,
                    DisputeDtoMapper.ToApi(dispute.Kind),
                    dispute.Reason,
                    photo.Url,
                    photo.Tags.Select(t => t.BibNormalized).Where(b => !string.IsNullOrWhiteSpace(b)).ToList()),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogWarning(ex, "Không gửi được bản sao khiếu nại ảnh {DisputeId} cho BTC giải {EventId}.",
                    dispute.Id, photo.EventId);
            }
        }

        return DisputeDtoMapper.ToDto(dispute);
    }
}

public sealed record ListOpenEventDisputesQuery(Guid EventId)
    : IRequest<IReadOnlyList<PhotoDisputeDto>>;

public sealed class ListOpenEventDisputesQueryHandler(
    IPhotoDisputeRepository disputes,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess) : IRequestHandler<ListOpenEventDisputesQuery, IReadOnlyList<PhotoDisputeDto>>
{
    public async Task<IReadOnlyList<PhotoDisputeDto>> Handle(
        ListOpenEventDisputesQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var list = await disputes.ListOpenByEventAsync(request.EventId, cancellationToken);
        return list.Select(d => DisputeDtoMapper.ToDto(d)).ToList();
    }
}

public sealed record ListMyDisputesQuery : IRequest<IReadOnlyList<PhotoDisputeDto>>;

public sealed class ListMyDisputesQueryHandler(
    IPhotoDisputeRepository disputes,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListMyDisputesQuery, IReadOnlyList<PhotoDisputeDto>>
{
    public async Task<IReadOnlyList<PhotoDisputeDto>> Handle(
        ListMyDisputesQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var list = await disputes.ListByReporterAsync(userId, cancellationToken);
        return list.Select(d => DisputeDtoMapper.ToDto(d)).ToList();
    }
}

public sealed record ListMyDisputesPagedQuery(
    string? Status = null,
    string? Kind = null,
    int Page = 1,
    int PageSize = 10) : IRequest<MyPhotoDisputesPagedDto>;

public sealed class ListMyDisputesPagedQueryHandler(
    IPhotoDisputeRepository disputes,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListMyDisputesPagedQuery, MyPhotoDisputesPagedDto>
{
    public async Task<MyPhotoDisputesPagedDto> Handle(
        ListMyDisputesPagedQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var safePage = Math.Max(1, request.Page);
        var safeSize = Math.Clamp(request.PageSize, 1, 100);
        var (rows, total, openCount) = await disputes.SearchByReporterPagedAsync(
            userId,
            request.Status,
            request.Kind,
            safePage,
            safeSize,
            cancellationToken);

        return new MyPhotoDisputesPagedDto(
            rows.Select(r => DisputeDtoMapper.ToDto(r.Dispute, r.PhotoUrl)).ToList(),
            safePage,
            safeSize,
            total,
            openCount);
    }
}

public sealed record GetMyDisputeQuery(Guid DisputeId) : IRequest<PhotoDisputeDto>;

public sealed class GetMyDisputeQueryHandler(
    IPhotoDisputeRepository disputes,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetMyDisputeQuery, PhotoDisputeDto>
{
    public async Task<PhotoDisputeDto> Handle(
        GetMyDisputeQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var d = await disputes.GetByIdAsync(request.DisputeId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy khiếu nại.");
        if (d.ReporterUserId != userId)
        {
            throw new DomainException("Khiếu nại không thuộc về bạn.");
        }

        return DisputeDtoMapper.ToDto(d);
    }
}

public sealed record ApproveDisputeCommand(Guid EventId, Guid DisputeId)
    : IRequest<PhotoDisputeDto>;

public sealed class ApproveDisputeCommandHandler(
    IPhotoDisputeRepository disputes,
    IPhotoAssetRepository photos,
    IPhotoUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess,
    IEventBus? eventBus = null) : IRequestHandler<ApproveDisputeCommand, PhotoDisputeDto>
{
    public async Task<PhotoDisputeDto> Handle(
        ApproveDisputeCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var d = await disputes.GetByIdAsync(request.DisputeId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy khiếu nại.");
        if (d.EventId != request.EventId)
        {
            throw new DomainException("Khiếu nại không thuộc giải này.");
        }

        d.Approve(userId);
        disputes.Update(d);

        var photo = await photos.GetByIdWithTagsAsync(d.PhotoId, cancellationToken);
        var bibs = photo?.Tags.Select(t => t.BibNormalized).ToArray() ?? [];
        if (photo is not null && photo.Status == PhotoStatus.RunnerReported)
        {
            if (d.Kind == PhotoDisputeKind.Removal)
            {
                // Removal request approved: hide the whole photo.
                photo.RemoveAtRunnerRequest();
            }
            else
            {
                // Wrong tag: keep in review queue for bib correction
                photo.ApplyOcrNeedsReview(
                    photo.Tags.Select(t => (t.BibNormalized, t.Confidence, t.BboxJson)).ToList());
            }

            photos.Update(photo);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await PhotoAudit.PublishAsync(eventBus,
            d.Kind == PhotoDisputeKind.Removal ? "PhotoRemovedOnRequest" : "PhotoDisputeApproved",
            userId, "Photo", d.PhotoId,
            new { d.EventId, disputeId = d.Id, kind = DisputeDtoMapper.ToApi(d.Kind), d.ReporterUserId, bibs }, cancellationToken);
        return DisputeDtoMapper.ToDto(d);
    }
}

public sealed record RejectDisputeCommand(Guid EventId, Guid DisputeId, string Reason)
    : IRequest<PhotoDisputeDto>;

public sealed class RejectDisputeCommandValidator : AbstractValidator<RejectDisputeCommand>
{
    public RejectDisputeCommandValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}

public sealed class RejectDisputeCommandHandler(
    IPhotoDisputeRepository disputes,
    IPhotoAssetRepository photos,
    IPhotoUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IEventStaffAccessQuery staffAccess,
    IEventBus? eventBus = null) : IRequestHandler<RejectDisputeCommand, PhotoDisputeDto>
{
    public async Task<PhotoDisputeDto> Handle(
        RejectDisputeCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        await BulkUploadPhotosCommandHandler.EnsurePhotographerAsync(
            request.EventId, userId, staffAccess, cancellationToken);

        var d = await disputes.GetByIdAsync(request.DisputeId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy khiếu nại.");
        if (d.EventId != request.EventId)
        {
            throw new DomainException("Khiếu nại không thuộc giải này.");
        }

        d.Reject(userId, request.Reason);
        disputes.Update(d);

        var photo = await photos.GetByIdWithTagsAsync(d.PhotoId, cancellationToken);
        photo?.RestoreAfterDisputeApproved();
        if (photo is not null)
        {
            photos.Update(photo);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await PhotoAudit.PublishAsync(eventBus, "PhotoDisputeRejected", userId, "Photo", d.PhotoId,
            new { d.EventId, disputeId = d.Id, kind = DisputeDtoMapper.ToApi(d.Kind), d.ReporterUserId, note = d.ReviewNote },
            cancellationToken);
        return DisputeDtoMapper.ToDto(d);
    }
}
