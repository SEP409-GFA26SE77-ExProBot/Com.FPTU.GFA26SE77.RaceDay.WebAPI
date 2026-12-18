using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Cancellations;

public sealed record CancelRaceEventResultDto(
    RaceEventDto Event,
    /// <summary>Số vé đã thanh toán được chuyển sang Finance để tạo yêu cầu hoàn 100% (Manager duyệt).</summary>
    int RefundCount,
    decimal RefundTotal,
    int CancelledUnpaidCount,
    int NotifiedCount);

public static class CancelEventLinks
{
    /// <summary>Gốc UserWeb để ghép link vé trong email (Frontend:UserAppUrl có thể kết thúc bằng /login).</summary>
    public static string UserWebBase(IConfiguration? configuration)
    {
        var raw = (configuration?["Frontend:UserAppUrl"] ?? "http://localhost:3000").Trim().TrimEnd('/');
        return raw.EndsWith("/login", StringComparison.OrdinalIgnoreCase) ? raw[..^"/login".Length] : raw;
    }
}

public sealed record CancelRaceEventCommand(Guid EventId, string Reason) : IRequest<CancelRaceEventResultDto>;

public sealed class CancelRaceEventCommandValidator : AbstractValidator<CancelRaceEventCommand>
{
    public CancelRaceEventCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty()
            .MinimumLength(RaceEvent.CancellationReasonMinLength)
            .MaximumLength(RaceEvent.CancellationReasonMaxLength);
    }
}

/// <summary>
/// BTC huỷ giải, có hiệu lực ngay (2026-12-14): giải → Cancelled; đơn chờ thanh toán bị huỷ; mỗi vé đã thanh toán
/// (chờ duyệt / đã xác nhận) bị huỷ. Dòng tiền do Manager nắm: phát <see cref="RaceEventCancelledIntegrationEvent"/>
/// để Finance tạo yêu cầu hoàn 100% tiền vé (VĐV nhập STK, Manager duyệt + chuyển qua VietQR). Phí gói giải không hoàn.
/// Chặn khi đã tới giờ mở check-in / nhận kit hoặc đã có VĐV check-in. Gửi email từng VĐV kèm link vé.
/// </summary>
public sealed class CancelRaceEventCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    TimeProvider clock,
    IEventBus? eventBus = null,
    RaceNotificationService? notifier = null,
    IConfiguration? configuration = null) : IRequestHandler<CancelRaceEventCommand, CancelRaceEventResultDto>
{
    public const string RegistrationNote = "BTC huỷ giải";

    public async Task<CancelRaceEventResultDto> Handle(CancelRaceEventCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var regs = await registrations.ListByEventAsync(race.Id, cancellationToken);
        if (regs.Any(r => r.CheckedInAtUtc.HasValue))
        {
            throw new DomainException("Đã có VĐV check-in nên không thể huỷ giải.");
        }

        race.CancelByOrganizer(request.Reason, now, KitPickupPolicy.Resolve(race).OpensAtUtc);

        var paid = new List<EventRegistration>();
        var refundTotal = 0m;
        var cancelledUnpaid = 0;
        foreach (var reg in regs)
        {
            switch (reg.Status)
            {
                case RegistrationStatus.PendingPayment:
                    reg.CancelUnpaid();
                    registrations.Update(reg);
                    cancelledUnpaid++;
                    break;
                case RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed:
                    refundTotal += reg.QuotedAmount ?? race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId)?.Price ?? 0m;
                    reg.MarkCancelledAfterRefund(RegistrationNote);
                    registrations.Update(reg);
                    paid.Add(reg);
                    break;
            }
        }

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (eventBus is not null)
        {
            // Finance tạo RefundRequest cho từng vé có payment Paid (đơn miễn phí tự bỏ qua).
            await eventBus.PublishAsync(
                new RaceEventCancelledIntegrationEvent(
                    race.Id, race.Name, race.OrganizerUserId, race.CancellationReason ?? string.Empty,
                    paid.Select(r => r.Id).ToList()),
                cancellationToken);
        }

        await EventAudit.PublishAsync(eventBus, EventAudit.EventCancelled, userId, "RaceEvent", race.Id,
            new { race.CancellationReason, paidRegistrations = paid.Count, refundTotal, cancelledUnpaid },
            cancellationToken);

        if (notifier is not null)
        {
            await notifier.NotifyEventCancelledAsync(
                race, paid, CancelEventLinks.UserWebBase(configuration), now, cancellationToken);
        }

        return new CancelRaceEventResultDto(
            RaceEventDtoMapper.ToDetail(race), paid.Count, refundTotal, cancelledUnpaid, paid.Count);
    }
}
