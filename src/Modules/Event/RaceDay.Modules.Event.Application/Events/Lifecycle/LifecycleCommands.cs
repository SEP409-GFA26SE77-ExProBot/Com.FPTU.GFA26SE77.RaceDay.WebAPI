using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;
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
    IEventCoursesReadQuery courses,
    IEventStaffMemberRepository? staff = null) : IRequestHandler<SubmitRaceEventCommand, RaceEventDto>
{
    public const string MapNotReadyCode = "MAP_NOT_READY";

    /// <summary>Cùng sai số với nút Áp dụng trên trang Thiết lập bản đồ.</summary>
    private const double RouteLengthToleranceKm = 0.2;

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

        if (!race.RegistrationOpensAtUtc.HasValue)
        {
            throw new DomainException(
                "Cần thiết lập thời điểm mở đăng ký ở mục Thông tin cơ bản trước khi gửi duyệt.");
        }

        RaceDay.Modules.Event.Domain.Events.TicketPricingValidator.Validate(
            race.TicketPricingJson,
            race.RegistrationOpensAtUtc,
            race.RegistrationClosesAtUtc,
            requireRegistrationWindow: true);

        if (staff is not null)
        {
            var members = await staff.ListByEventAsync(race.Id, cancellationToken: cancellationToken);
            var missing = StaffCoverage.MissingByDistance(race.Distances, members);
            if (missing.Count > 0)
            {
                throw new DomainException(StaffCoverage.Message(missing), StaffCoverage.ErrorCode);
            }
        }

        // Gửi duyệt xong là khoá bản đồ, nên cự ly nào cũng phải vẽ xong từ bước này.
        var routes = await courses.ListAsync(race.Id, cancellationToken);
        var unfinished = race.Distances
            .Select(d => MapProblem(d, routes.FirstOrDefault(r => r.DistanceId == d.Id)))
            .OfType<string>()
            .ToList();
        if (unfinished.Count > 0)
        {
            throw new DomainException(
                $"Chưa vẽ xong bản đồ. {string.Join("; ", unfinished)}. "
                + "Vào Thiết lập bản đồ vẽ và bấm Áp dụng trước khi gửi duyệt.",
                MapNotReadyCode);
        }

        race.SubmitForApproval();
        events.Update(race);
        await eventBus.PublishAsync(
            new RaceEventSubmittedIntegrationEvent(race.Id, race.Name, race.OrganizerUserId),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RaceEventDtoMapper.ToDetail(race);
    }

    private static string? MapProblem(EventDistance distance, RaceCourseSnapshot? route)
    {
        if (route is null || route.Polyline.Count < 2 || route.DistanceKm <= 0)
        {
            return $"{distance.Name}: chưa có lộ trình";
        }

        // Đổi số km sau khi vẽ thì lộ trình cũ không còn khớp cự ly.
        return Math.Round(Math.Abs(route.DistanceKm - distance.DistanceKm), 3) > RouteLengthToleranceKm
            ? $"{distance.Name}: lộ trình dài {route.DistanceKm:0.##} km, lệch quá 200 m so với cự ly {distance.DistanceKm:0.##} km"
            : null;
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
