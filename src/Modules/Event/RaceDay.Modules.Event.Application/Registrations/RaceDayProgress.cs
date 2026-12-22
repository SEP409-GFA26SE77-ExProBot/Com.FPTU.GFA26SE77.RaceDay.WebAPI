using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>One step of a runner's registration timeline (oldest first in DTOs).</summary>
public sealed record RegistrationTimelineItemDto(string Step, DateTime OccurredAtUtc, string? Note);

/// <summary>Read side of event.event_registration_timeline.</summary>
public interface IRegistrationTimelineQuery
{
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<RegistrationTimelineItemDto>>> ListAsync(
        IReadOnlyCollection<Guid> registrationIds,
        CancellationToken cancellationToken = default);
}

/// <summary>Sends race-day notifications to RaceMonitoring. Never throws: a failed notification must not undo the action.</summary>
public static class RaceDayNotifier
{
    public static OpsNotificationInput RaceStatus(
        EventRegistration reg, string eventName, string? distanceName, RaceStatus status, string reason, DateTime atUtc)
        => new(reg.EventId, eventName, status switch
            {
                Domain.Registrations.RaceStatus.DNS => OpsNotificationTypes.RunnerDns,
                Domain.Registrations.RaceStatus.DNF => OpsNotificationTypes.RunnerDnf,
                _ => OpsNotificationTypes.RunnerDq
            },
            reg.Id, reg.BibNumber, reg.FullName, distanceName, reason, atUtc);

    public static OpsNotificationInput KitNotReceived(EventRegistration reg, string eventName, string? distanceName)
        => new(reg.EventId, eventName, OpsNotificationTypes.KitNotReceived, reg.Id, reg.BibNumber, reg.FullName,
            distanceName,
            string.IsNullOrWhiteSpace(reg.KitNotReceivedNote)
                ? "VĐV báo chưa nhận được kit."
                : reg.KitNotReceivedNote,
            reg.KitNotReceivedReportedAtUtc ?? DateTime.UtcNow);

    public static async Task SendAsync(
        IOpsNotificationSink? sink,
        ILogger? logger,
        IReadOnlyCollection<OpsNotificationInput> items,
        CancellationToken cancellationToken)
    {
        if (sink is null || items.Count == 0) return;
        try
        {
            await sink.RecordAsync(items, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning(ex, "Không ghi được {Count} thông báo ngày đua.", items.Count);
        }
    }

    public static string? DistanceName(RaceEvent? race, Guid distanceId)
    {
        try
        {
            return race?.GetDistance(distanceId).Name;
        }
        catch (DomainException)
        {
            return null;
        }
    }
}

public sealed record KitConfirmationDto(
    Guid RegistrationId,
    string BibNumber,
    string FullName,
    DateTime KitCollectedAtUtc,
    bool AlreadyConfirmed,
    string? ProxyName);

/// <summary>Staff confirm the kit was handed over, after the check-in scan. Same access as POST /check-in.</summary>
public sealed record KitHandoverRequest(string? ProxyName, string? ProxyIdNumber, string? OutsideWindowReason);

public sealed record ConfirmKitCollectedCommand(Guid EventId, Guid RegistrationId,
    KitHandoverRequest? Handover = null, KitPhotoUpload? Photo = null)
    : IRequest<KitConfirmationDto>;

public sealed class ConfirmKitCollectedCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus? eventBus = null,
    KitPhotoPolicy? photoPolicy = null,
    IKitPhotoStorage? photoStorage = null) : IRequestHandler<ConfirmKitCollectedCommand, KitConfirmationDto>
{
    public async Task<KitConfirmationDto> Handle(ConfirmKitCollectedCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var allowed = currentUser.IsAdmin
            || race.OrganizerUserId == userId
            || await staff.ExistsActiveStaffUserAsync(request.EventId, userId, cancellationToken);
        if (!allowed)
        {
            throw new DomainException("Bạn không có quyền xác nhận phát kit của giải này.");
        }

        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        if (reg.EventId != request.EventId)
        {
            throw new DomainException("Đăng ký không thuộc giải này.");
        }

        if (reg.KitCollectedAtUtc is { } originalTime)
            return new KitConfirmationDto(reg.Id, reg.BibNumber ?? string.Empty, reg.FullName,
                originalTime, true, reg.KitProxyName);

        if (request.Photo is null && photoPolicy?.Required == true)
            throw new DomainException("Cần chụp ảnh xác nhận đã nhận kit.", "KIT_PHOTO_REQUIRED");
        if (request.Photo is { } photo && KitPhotoPolicy.ContentType(photo.Bytes) is null)
            throw new DomainException("Ảnh nhận kit phải là JPEG hoặc PNG và tối đa 2 MB.");

        var now = DateTime.UtcNow;
        if (reg.RequiresTicketClaim && (request.Handover is null || race.Status == RaceEventStatus.Cancelled))
            throw new DomainException("Cần xác nhận phát kit bằng giao diện mới.");
        var reason = request.Handover?.OutsideWindowReason?.Trim();
        if (reg.RequiresTicketClaim && !currentUser.IsAdmin && race.OrganizerUserId != userId
            && !RaceDay.Modules.Event.Application.KitPickup.KitPickupPolicy.Resolve(race).Contains(now)
            && string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Nhập lý do phát kit ngoài giờ.",
                RaceDay.Modules.Event.Application.KitPickup.KitPickupPolicy.OutsideWindowCode);
        if (reason?.Length > EventRegistration.KitReasonMaxLength)
            throw new DomainException("Lý do phát ngoài giờ quá dài.");
        var proxyId = CheckInRegistrationCommandHandler.NormalizeIdNumber(request.Handover?.ProxyIdNumber);
        var firstTime = reg.ConfirmKitCollected(userId, now, request.Handover?.ProxyName, proxyId, reason);
        if (firstTime)
        {
            if (request.Photo is { } receipt)
            {
                var raceEnd = RaceLocalTime.ToUtc((race.EndDate ?? race.EventDate).AddDays(1), TimeOnly.MinValue);
                receipt.StorageAttempted = true;
                await (photoStorage ?? throw new InvalidOperationException("Kit photo storage is unavailable."))
                    .SaveAsync(receipt.Key, receipt.Bytes, cancellationToken);
                reg.AttachKitPhoto(receipt.Key, (raceEnd > now ? raceEnd : now).AddDays(30));
            }
            registrations.Update(reg);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await EventAudit.PublishAsync(eventBus, EventAudit.KitReceivedConfirmed, userId, "Registration", reg.Id,
                new { reg.EventId, reg.BibNumber, reg.KitCollectedAtUtc, proxyName = reg.KitProxyName }, cancellationToken);
        }

        return new KitConfirmationDto(reg.Id, reg.BibNumber ?? string.Empty, reg.FullName,
            reg.KitCollectedAtUtc!.Value, !firstTime, reg.KitProxyName);
    }
}

public sealed record ReportKitNotReceivedRequest(string? Note);

public sealed record KitNotReceivedReportDto(Guid RegistrationId, DateTime ReportedAtUtc);

/// <summary>Runner presses «Chưa nhận kit»: status stays, Race-staff get a notification.</summary>
public sealed record ReportKitNotReceivedCommand(Guid RegistrationId, string? Note) : IRequest<KitNotReceivedReportDto>;

public sealed class ReportKitNotReceivedCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus? eventBus = null,
    IOpsNotificationSink? notifications = null,
    ILogger<ReportKitNotReceivedCommandHandler>? logger = null)
    : IRequestHandler<ReportKitNotReceivedCommand, KitNotReceivedReportDto>
{
    public async Task<KitNotReceivedReportDto> Handle(ReportKitNotReceivedCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        if (reg.RunnerUserId != userId)
        {
            throw new DomainException("Không tìm thấy đăng ký.");
        }

        reg.ReportKitNotReceived(userId, request.Note, DateTime.UtcNow);
        registrations.Update(reg);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.KitNotReceivedReported, userId, "Registration", reg.Id,
            new { reg.EventId, reg.BibNumber, note = reg.KitNotReceivedNote }, cancellationToken);

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        await RaceDayNotifier.SendAsync(notifications, logger,
            [RaceDayNotifier.KitNotReceived(reg, race?.Name ?? string.Empty, RaceDayNotifier.DistanceName(race, reg.DistanceId))],
            cancellationToken);
        return new KitNotReceivedReportDto(reg.Id, reg.KitNotReceivedReportedAtUtc!.Value);
    }
}
