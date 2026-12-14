using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Application.Time;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record ChangeRaceStatusCommand(Guid EventId, Guid RegistrationId, string Status, string Reason)
    : IRequest<RaceStatusChangeDto>;
public sealed record RaceStatusChangeDto(Guid RegistrationId, Guid EventId, string? BibNumber,
    string PreviousStatus, string RaceStatus, string Reason, DateTime ChangedAtUtc, Guid ChangedByUserId);

public sealed class ChangeRaceStatusCommandValidator : AbstractValidator<ChangeRaceStatusCommand>
{
    public ChangeRaceStatusCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.RegistrationId).NotEmpty();
        RuleFor(x => x.Status).Must(x => x?.Trim().ToLowerInvariant() is "dns" or "dnf" or "dq")
            .WithMessage("Trạng thái phải là dns, dnf hoặc dq.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}

public sealed class ChangeRaceStatusCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    IRaceStatusChangeRepository changes,
    IEventUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    TimeProvider clock,
    IOpsNotificationSink? notifications = null,
    ILogger<ChangeRaceStatusCommandHandler>? logger = null) : IRequestHandler<ChangeRaceStatusCommand, RaceStatusChangeDto>
{
    public async Task<RaceStatusChangeDto> Handle(ChangeRaceStatusCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (userId == Guid.Empty) throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        await RaceStatusAccess.EnsureCanManageAsync(race, userId, currentUser, staff, cancellationToken);

        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        if (reg.EventId != request.EventId)
            throw new DomainException("Đăng ký không thuộc giải này.");
        if (reg.Status is not (RegistrationStatus.Confirmed or RegistrationStatus.Finished))
            throw new DomainException("Chỉ đăng ký đã được duyệt mới được cập nhật trạng thái thi đấu.");

        var target = request.Status?.Trim().ToLowerInvariant() switch
        {
            "dns" => RaceStatus.DNS,
            "dnf" => RaceStatus.DNF,
            "dq" => RaceStatus.DQ,
            _ => throw new DomainException("Trạng thái phải là dns, dnf hoặc dq.")
        };
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            throw new DomainException("Lý do bắt buộc và không được vượt quá 1000 ký tự.");

        if (reg.RaceStatus == target)
        {
            var previous = await changes.GetLatestAsync(reg.Id, cancellationToken);
            if (previous is not null && previous.Status == target && previous.Reason == request.Reason.Trim())
                return ToDto(reg, previous);
            throw new DomainException("Không thể thay đổi lý do của quyết định đã ghi nhận.");
        }

        // Kết quả đã công bố là cơ sở trao giải — khóa đổi trạng thái thi đấu cho tới khi BTC hủy công bố.
        race.GetDistance(reg.DistanceId).EnsureResultsEditable();

        // EventDate + distance/event start time are Vietnam wall-clock values.
        var startTime = race.GetDistance(reg.DistanceId).StartAt ?? race.StartTime;
        DateTime? scheduledStart = startTime.HasValue
            ? RaceLocalTime.ToUtc(race.EventDate, startTime.Value)
            : null;
        var change = reg.ChangeRaceStatus(target, request.Reason, userId,
            clock.GetUtcNow().UtcDateTime, scheduledStart);
        registrations.Update(reg);
        await changes.AddAsync(change, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await RaceDayNotifier.SendAsync(notifications, logger,
            [RaceDayNotifier.RaceStatus(reg, race.Name, RaceDayNotifier.DistanceName(race, reg.DistanceId),
                change.Status, change.Reason, change.ChangedAtUtc)],
            cancellationToken);
        return ToDto(reg, change);
    }

    private static RaceStatusChangeDto ToDto(EventRegistration reg, RaceStatusChange change) => new(
        reg.Id, reg.EventId, reg.BibNumber, RegistrationDtoMapper.ToApiRaceStatus(change.PreviousStatus),
        RegistrationDtoMapper.ToApiRaceStatus(change.Status), change.Reason, change.ChangedAtUtc, change.ChangedByUserId);
}

/// <summary>Who may record DNS/DNF/DQ: Admin, the event owner, or an Active Race-staff linked to this event.</summary>
public static class RaceStatusAccess
{
    /// <returns>Display name of the actor: the staff name, the organizer name, or null for an admin.</returns>
    public static async Task<string?> EnsureCanManageAsync(RaceEvent race, Guid userId, ICurrentUserAccessor currentUser,
        IEventStaffMemberRepository staff, CancellationToken cancellationToken)
    {
        if (race.OrganizerUserId == userId) return race.Organizer.Name;
        if (currentUser.IsAdmin) return null;
        var assignments = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
        var member = assignments.FirstOrDefault(x => x.EventId == race.Id && x.UserId == userId
            && x.Status == EventStaffStatus.Active
            && x.Role == EventStaffRole.RaceStaff);
        if (member is not null) return await staff.GetDisplayNameAsync(member.Id, cancellationToken) ?? "Nhân sự";
        throw new DomainException("Bạn không có quyền cập nhật trạng thái thi đấu của giải này.");
    }
}
