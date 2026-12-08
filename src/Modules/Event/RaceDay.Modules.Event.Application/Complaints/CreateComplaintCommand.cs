using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Complaints;

public sealed record CreateComplaintCommand(
    Guid EventId,
    Guid DistanceId,
    string Title,
    string Content,
    IReadOnlyList<string>? EvidenceLinks,
    string? Category = null) : IRequest<EventComplaintDto>;

public sealed class CreateComplaintCommandValidator : AbstractValidator<CreateComplaintCommand>
{
    public CreateComplaintCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.DistanceId).NotEmpty();

        // Thiếu danh mục (client cũ) thì coi là "other"; có gửi thì phải là danh mục khiếu nại gửi BTC.
        RuleFor(x => x.Category)
            .Must(x => x is null || (ComplaintCategories.TryParse(x, out var c) && c != Domain.Complaints.ComplaintCategory.Photo))
            .WithMessage("Danh mục khiếu nại không hợp lệ.");

        // Validate cho Title mới thêm
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);

        RuleFor(x => x.Content).NotEmpty().MaximumLength(2000);

        // Validate giới hạn tối đa 5 link bằng chứng
        RuleFor(x => x.EvidenceLinks)
            .Must(x => x is { Count: >= 1 and <= 5 })
            .WithMessage("Cần từ 1 đến 5 link bằng chứng.");
        RuleForEach(x => x.EvidenceLinks).Must(link =>
            Uri.TryCreate(link, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("Link bằng chứng phải là URL http hoặc https hợp lệ.");
    }
}

public sealed class CreateComplaintCommandHandler(
    IRaceEventRepository events,
    IEventComplaintRepository complaints,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CreateComplaintCommand, EventComplaintDto>
{
    public async Task<EventComplaintDto> Handle(CreateComplaintCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập để gửi khiếu nại.");

        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải đấu.");

        var distance = race.GetDistance(request.DistanceId);

        // Khởi tạo entity kèm Title và EvidenceLinks
        var complaint = EventComplaint.Create(
            race.Id,
            distance.Id,
            userId,
            request.Title,
            request.Content,
            request.EvidenceLinks,
            ComplaintCategories.TryParse(request.Category, out var category) ? category : ComplaintCategory.Other);

        await complaints.AddAsync(complaint, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Trả về DTO đã được cập nhật thêm trường Title, EvidenceLinks và ProcessingStatus
        return new EventComplaintDto(
            complaint.Id,
            race.Id,
            race.Name,
            distance.Id,
            distance.Name,
            userId,
            complaint.Title,
            complaint.Content,
            complaint.GetEvidenceLinks(),
            complaint.Status.ToString().ToLowerInvariant(),
            "unprocessed", // Vì đơn mới tạo luôn ở trạng thái Pending (Chưa xử lý)
            complaint.ResponseContent,
            complaint.CreatedAtUtc,
            complaint.RepliedAtUtc,
            ComplaintSources.ToApi(complaint.Source),
            complaint.BibNumber, ComplaintCategories.ToApi(complaint.Category));
    }
}

/// <summary>
/// Race-staff đang được phân công ở giải báo lỗi thời gian/kết quả cho BTC. Dùng chung bảng và trang khiếu nại của BTC
/// (Source = RaceStaff); link minh chứng không bắt buộc.
/// </summary>
public sealed record CreateStaffTimingReportCommand(
    Guid EventId,
    Guid DistanceId,
    string? BibNumber,
    string Title,
    string Content,
    IReadOnlyList<string>? EvidenceLinks) : IRequest<EventComplaintDto>;

public sealed class CreateStaffTimingReportCommandValidator : AbstractValidator<CreateStaffTimingReportCommand>
{
    public CreateStaffTimingReportCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.DistanceId).NotEmpty();
        RuleFor(x => x.BibNumber).MaximumLength(EventComplaint.MaxBibLength);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Content).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.EvidenceLinks)
            .Must(x => x is null || x.Count <= 5)
            .WithMessage("Tối đa 5 link bằng chứng.");
        RuleForEach(x => x.EvidenceLinks).Must(link =>
            Uri.TryCreate(link, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("Link bằng chứng phải là URL http hoặc https hợp lệ.");
    }
}

public sealed class CreateStaffTimingReportCommandHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventComplaintRepository complaints,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CreateStaffTimingReportCommand, EventComplaintDto>
{
    public async Task<EventComplaintDto> Handle(CreateStaffTimingReportCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var assignments = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
        if (!assignments.Any(x => x.EventId == request.EventId
                                  && x.Status == Domain.Staff.EventStaffStatus.Active
                                  && x.Role == Domain.Staff.EventStaffRole.RaceStaff))
        {
            throw new DomainException("Chỉ Race-staff đang được phân công ở giải mới gửi được báo lỗi thời gian.");
        }

        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải đấu.");
        var distance = race.GetDistance(request.DistanceId);
        var complaint = EventComplaint.CreateTimingReport(
            race.Id, distance.Id, userId, request.BibNumber, request.Title, request.Content, request.EvidenceLinks);

        await complaints.AddAsync(complaint, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new EventComplaintDto(
            complaint.Id, race.Id, race.Name, distance.Id, distance.Name, userId, complaint.Title, complaint.Content,
            complaint.GetEvidenceLinks(), complaint.Status.ToString().ToLowerInvariant(), "unprocessed",
            complaint.ResponseContent, complaint.CreatedAtUtc, complaint.RepliedAtUtc,
            ComplaintSources.RaceStaff, complaint.BibNumber, ComplaintCategories.ToApi(complaint.Category));
    }
}
