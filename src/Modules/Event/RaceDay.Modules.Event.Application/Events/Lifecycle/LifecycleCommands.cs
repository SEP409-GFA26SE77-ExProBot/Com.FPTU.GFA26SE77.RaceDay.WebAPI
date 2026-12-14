using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

public sealed record SubmitRaceEventCommand(Guid EventId) : IRequest<RaceEventDto>;

public sealed class SubmitRaceEventCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEventStaffMemberRepository? staff = null) : IRequestHandler<SubmitRaceEventCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(SubmitRaceEventCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        if (!InputRules.IsValidVietnamPhone(race.Organizer.Phone))
        {
            throw new DomainException(
                "Cần cập nhật SĐT ban tổ chức hợp lệ (VD: 0901234567) trước khi gửi duyệt.");
        }

        if (race.Organizer.Email.Contains("pending-", StringComparison.OrdinalIgnoreCase)
            || race.Organizer.Email.Contains("@update.raceday.vn", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Cần cập nhật email ban tổ chức thật trước khi gửi duyệt.");
        }

        if (!race.RegistrationOpensAtUtc.HasValue || !race.RegistrationClosesAtUtc.HasValue)
        {
            throw new DomainException(
                "Cần thiết lập đầy đủ thời điểm mở và đóng đăng ký ở mục Thông tin cơ bản trước khi gửi duyệt.");
        }

        RaceDay.Modules.Event.Domain.Events.TicketPricingValidator.Validate(
            race.TicketPricingJson,
            race.RegistrationOpensAtUtc,
            race.RegistrationClosesAtUtc,
            requireRegistrationWindow: true);

        if (staff is not null)
        {
            var members = await staff.ListByEventAsync(race.Id, cancellationToken: cancellationToken);
            var activeMembers = members.Where(m => m.Status != EventStaffStatus.Revoked).ToList();
            var hasRaceStaff = activeMembers.Any(m => m.Role == EventStaffRole.RaceStaff);
            var hasPhotographer = activeMembers.Any(m => m.Role == EventStaffRole.Photographer);
            if (!hasRaceStaff && !hasPhotographer)
            {
                throw new DomainException("Cần thêm tối thiểu 1 Race Staff và 1 Photographer trước khi gửi duyệt giải.");
            }
            if (!hasRaceStaff)
            {
                throw new DomainException("Cần thêm tối thiểu 1 Race Staff trước khi gửi duyệt giải.");
            }
            if (!hasPhotographer)
            {
                throw new DomainException("Cần thêm tối thiểu 1 Photographer trước khi gửi duyệt giải.");
            }
        }

        race.SubmitForApproval();
        events.Update(race);
        await eventBus.PublishAsync(
            new RaceEventSubmittedIntegrationEvent(race.Id, race.Name, race.OrganizerUserId),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RaceEventDtoMapper.ToDetail(race);
    }
}

public sealed record ApproveRaceEventCommand(Guid EventId, bool OpenRegistration = false) : IRequest<RaceEventDto>;

public sealed class ApproveRaceEventCommandHandler(
    IRaceEventRepository events,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    RaceNotificationService? notificationService = null) : IRequestHandler<ApproveRaceEventCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(ApproveRaceEventCommand request, CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        race.Approve();
        if (request.OpenRegistration)
        {
            race.OpenRegistration();
        }

        events.Update(race);
        await eventBus.PublishAsync(
            new RaceEventApprovedIntegrationEvent(race.Id, race.Name, race.OrganizerUserId),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notificationService is not null)
        {
            await notificationService.NotifyEventApprovedAsync(race, request.OpenRegistration, cancellationToken);
        }
        return RaceEventDtoMapper.ToDetail(race);
    }
}

public sealed record RejectRaceEventCommand(Guid EventId, string Reason) : IRequest<RaceEventDto>;

public sealed class RejectRaceEventCommandValidator : AbstractValidator<RejectRaceEventCommand>
{
    public RejectRaceEventCommandValidator()
        => RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
}

public sealed class RejectRaceEventCommandHandler(
    IRaceEventRepository events,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    RaceNotificationService? notificationService = null) : IRequestHandler<RejectRaceEventCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(RejectRaceEventCommand request, CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        race.Reject(request.Reason);
        events.Update(race);
        await eventBus.PublishAsync(
            new RaceEventRejectedIntegrationEvent(race.Id, race.Name, race.OrganizerUserId, request.Reason),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notificationService is not null)
        {
            await notificationService.NotifyEventRejectedAsync(race, request.Reason, cancellationToken);
        }
        return RaceEventDtoMapper.ToDetail(race);
    }
}

public sealed record OpenRegistrationCommand(Guid EventId) : IRequest<RaceEventDto>;

public sealed class OpenRegistrationCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<OpenRegistrationCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(OpenRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        race.OpenRegistration();
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RaceEventDtoMapper.ToDetail(race);
    }
}

public sealed record CloseRegistrationCommand(Guid EventId) : IRequest<RaceEventDto>;

public sealed class CloseRegistrationCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CloseRegistrationCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(CloseRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        race.CloseRegistration();
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RaceEventDtoMapper.ToDetail(race);
    }
}
