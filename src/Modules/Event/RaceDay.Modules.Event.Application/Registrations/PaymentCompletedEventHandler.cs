using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed class PaymentCompletedEventHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEmailSender emailSender,
    ILogger<PaymentCompletedEventHandler> logger,
    IUserPushNotifier? pushNotifier = null,
    IUserNotificationRepository? inbox = null,
    IRegistrationGroupRepository? groups = null,
    RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts = null) : INotificationHandler<IntegrationEventOccurred>
{
    public async Task Handle(IntegrationEventOccurred notification, CancellationToken cancellationToken)
    {
        if (notification.Event is not PaymentCompletedIntegrationEvent paid)
        {
            return;
        }

        var reg = await registrations.GetByIdAsync(paid.RegistrationId, cancellationToken)
            ?? throw new DomainException($"Registration {paid.RegistrationId} not found for payment.");

        if (reg.Status == RegistrationStatus.Cancelled)
        {
            await HandleLatePaymentAsync(reg, paid, cancellationToken);
            return;
        }

        if (reg.Status != RegistrationStatus.PendingPayment)
        {
            return;
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var distance = race.GetDistance(reg.DistanceId);
        var held = reg.HasSlotHold;

        // Hold còn → slot đã nằm trong RegisteredCount. Hold đã nhả (TTL) → reserve lại.
        if (!held)
        {
            if (!await events.TryReserveDistanceSlotAsync(reg.DistanceId, cancellationToken))
            {
                await TriggerLatePaymentRefundAsync(
                    reg,
                    paid,
                    "[Thanh toán muộn] Giữ chỗ đã hết hạn và cự ly không còn slot — tạo yêu cầu hoàn 100% chờ Manager duyệt.",
                    cancellationToken);
                return;
            }

            race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
                ?? throw new DomainException("Không tìm thấy giải.");
            distance = race.GetDistance(reg.DistanceId);
        }

        reg.MarkPaidPendingApproval();
        await TrackGroupAsync(reg, memberRestored: true, cancellationToken);
        await FinalizePaidRegistrationAsync(reg, race, distance, paid, cancellationToken);
    }

    /// <summary>
    /// Cập nhật trạng thái nhóm theo từng người (chỉ sửa entity, lưu chung với SaveChanges của người đó):
    /// có người phải hoàn tiền → PartiallyRefunded (không bị «Paid» của người khác ghi đè); còn lại → Paid.
    /// </summary>
    private async Task TrackGroupAsync(EventRegistration reg, bool memberRestored, CancellationToken cancellationToken)
    {
        if (groups is null || reg.GroupId is not Guid groupId)
        {
            return;
        }

        var group = await groups.GetByIdAsync(groupId, cancellationToken);
        if (group is null)
        {
            return;
        }

        if (memberRestored)
        {
            group.MarkPaid();
        }
        else
        {
            group.MarkPartiallyRefunded();
        }

        groups.Update(group);
    }

    private async Task HandleLatePaymentAsync(
        EventRegistration reg,
        PaymentCompletedIntegrationEvent paid,
        CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        if (race is null)
        {
            await TriggerLatePaymentRefundAsync(
                reg,
                paid,
                "[Thanh toán muộn] Không tìm thấy giải sau khi thanh toán muộn — chờ Manager duyệt hoàn 100%.",
                cancellationToken);
            return;
        }

        var siblings = await RunnerSiblings.ListActiveAsync(registrations, reg, cancellationToken);
        if (LatePaymentSupport.HasActiveSibling(siblings, reg.Id)
            || (reg.RecipientEmailNormalized is { } email
                && (await registrations.ListByEventAsync(reg.EventId, cancellationToken)).Any(r =>
                    r.Id != reg.Id && TicketClaimPolicy.EmailConflict(r, [email], DateTime.UtcNow))))
        {
            await TriggerLatePaymentRefundAsync(
                reg,
                paid,
                "[Thanh toán muộn] Bạn đã có đăng ký hiệu lực khác trên giải này — tạo yêu cầu hoàn 100% chờ Manager duyệt.",
                cancellationToken);
            return;
        }

        var now = DateTime.UtcNow;
        var canReopen = LatePaymentSupport.CanReopenForLatePayment(race, now);

        if (!canReopen || !await events.TryReserveDistanceSlotAsync(reg.DistanceId, cancellationToken))
        {
            var reason = !canReopen
                ? "[Thanh toán muộn] Giải đã đóng đăng ký hoặc tạm ngưng sau khi hết giữ chỗ — tạo yêu cầu hoàn 100% chờ Manager duyệt."
                : "[Thanh toán muộn] Hết thời gian giữ chỗ và cự ly đã hết slot — tạo yêu cầu hoàn 100% chờ Manager duyệt.";
            await TriggerLatePaymentRefundAsync(reg, paid, reason, cancellationToken);
            return;
        }

        race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var distance = race.GetDistance(reg.DistanceId);

        reg.RestoreFromLatePayment();
        await TrackGroupAsync(reg, memberRestored: true, cancellationToken);
        await LatePaymentSupport.FinalizePaidRegistrationAsync(
            reg, race, distance, paid.Amount, paid.Currency,
            events, registrations, unitOfWork, eventBus, emailSender, logger, cancellationToken, pushNotifier, inbox, accounts);

        await eventBus.PublishAsync(
            new LatePaymentRestoredIntegrationEvent(paid.PaymentId, reg.Id, reg.EventId, reg.UserId),
            cancellationToken);
        logger.LogInformation(
            "Late payment {PaymentId} restored cancelled registration {RegistrationId} on event {EventId}.",
            paid.PaymentId, reg.Id, reg.EventId);
    }

    private Task FinalizePaidRegistrationAsync(
        EventRegistration reg,
        RaceEvent race,
        EventDistance distance,
        PaymentCompletedIntegrationEvent paid,
        CancellationToken cancellationToken)
        => LatePaymentSupport.FinalizePaidRegistrationAsync(
            reg, race, distance, paid.Amount, paid.Currency,
            events, registrations, unitOfWork, eventBus, emailSender, logger, cancellationToken, pushNotifier, inbox, accounts);

    private async Task TriggerLatePaymentRefundAsync(
        EventRegistration reg,
        PaymentCompletedIntegrationEvent paid,
        string reason,
        CancellationToken cancellationToken)
    {
        reg.RecordLatePaymentRefundPending(reason);
        registrations.Update(reg);
        await TrackGroupAsync(reg, memberRestored: false, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await eventBus.PublishAsync(
            new LatePaymentRefundRequiredIntegrationEvent(
                paid.PaymentId,
                reg.Id,
                reg.EventId,
                reg.UserId,
                paid.Amount,
                paid.Currency,
                reason),
            cancellationToken);

        logger.LogWarning(
            "Late payment {PaymentId} could not restore registration {RegistrationId} — created Manager refund claim.",
            paid.PaymentId, reg.Id);
    }
}

/// <summary>
/// Khôi phục đơn Cancelled khi đối soát phát hiện đã thanh toán muộn (Option A).
/// Trả true nếu còn slot và khôi phục thành công; false nếu hết slot / không thể khôi phục.
/// </summary>
public sealed record RestoreLateRegistrationCommand(Guid RegistrationId) : IRequest<bool>;

public sealed class RestoreLateRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEmailSender emailSender,
    ILogger<RestoreLateRegistrationCommandHandler> logger,
    IUserPushNotifier? pushNotifier = null,
    IUserNotificationRepository? inbox = null,
    RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts = null) : IRequestHandler<RestoreLateRegistrationCommand, bool>
{
    public async Task<bool> Handle(RestoreLateRegistrationCommand request, CancellationToken cancellationToken)
    {
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken);
        if (reg is null || reg.Status != RegistrationStatus.Cancelled)
        {
            return false;
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        if (race is null)
        {
            return false;
        }

        var siblings = await RunnerSiblings.ListActiveAsync(registrations, reg, cancellationToken);
        if (LatePaymentSupport.HasActiveSibling(siblings, reg.Id))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        if (!LatePaymentSupport.CanReopenForLatePayment(race, now)
            || !await events.TryReserveDistanceSlotAsync(reg.DistanceId, cancellationToken))
        {
            return false;
        }

        race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var distance = race.GetDistance(reg.DistanceId);
        reg.RestoreFromLatePayment();
        await LatePaymentSupport.FinalizePaidRegistrationAsync(
            reg,
            race,
            distance,
            reg.QuotedAmount ?? distance.Price,
            distance.Currency,
            events,
            registrations,
            unitOfWork,
            eventBus,
            emailSender,
            logger,
            cancellationToken,
            pushNotifier,
            inbox,
            accounts);

        await eventBus.PublishAsync(
            new LatePaymentRestoredIntegrationEvent(Guid.Empty, reg.Id, reg.EventId, reg.UserId),
            cancellationToken);

        return true;
    }
}

internal static class LatePaymentSupport
{
    public static bool HasActiveSibling(IReadOnlyList<EventRegistration> siblings, Guid currentRegId)
        => siblings.Any(x =>
            x.Id != currentRegId
            && x.Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed or RegistrationStatus.Finished);

    public static bool CanReopenForLatePayment(RaceEvent race, DateTime utcNow)
        => race.Status == RaceEventStatus.RegistrationOpen
           && !race.IsPackageExpired(utcNow)
           && (race.RegistrationClosesAtUtc is null || race.RegistrationClosesAtUtc > utcNow);

    public static async Task FinalizePaidRegistrationAsync(
        EventRegistration reg,
        RaceEvent race,
        EventDistance distance,
        decimal paidAmount,
        string paidCurrency,
        IRaceEventRepository events,
        IEventRegistrationRepository registrations,
        IEventUnitOfWork unitOfWork,
        IEventBus eventBus,
        IEmailSender emailSender,
        ILogger logger,
        CancellationToken cancellationToken,
        IUserPushNotifier? pushNotifier = null,
        IUserNotificationRepository? inbox = null,
        RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts = null)
    {
        registrations.Update(reg);

        // Chỉ hủy đơn chờ TT khác của CÙNG VĐV (cùng chủ TK tự đăng ký hoặc cùng CCCD) — không đụng đơn của người khác trong nhóm.
        var siblings = await RunnerSiblings.ListActiveAsync(registrations, reg, cancellationToken);
        foreach (var unpaid in siblings.Where(x =>
                     x.Id != reg.Id && x.Status == RegistrationStatus.PendingPayment))
        {
            try
            {
                var unpaidDistance = race.GetDistance(unpaid.DistanceId);
                RegistrationSlotHold.TryReleaseHeldSlot(unpaid, unpaidDistance);
            }
            catch (DomainException)
            {
                if (unpaid.HasSlotHold)
                {
                    await events.ReleaseDistanceSlotAsync(unpaid.DistanceId, cancellationToken);
                    unpaid.ClearSlotHold();
                }
            }

            unpaid.CancelUnpaid();
            registrations.Update(unpaid);
        }

        if (reg.RequiresTicketClaim && reg.ClaimedAtUtc is null)
        {
            var now = DateTime.UtcNow;
            var expires = TicketClaimPolicy.InvitationExpiry(race, distance, now);
            // Xếp email trước rồi mới gắn vé: vé đã có chủ thì không xếp email được nữa.
            if (expires > now)
                reg.QueueTicketClaim(now, expires);
            if (!reg.IsProxy)
                reg.ClaimTicket(reg.UserId, now);
            else
                await TryClaimForMemberAsync(reg, accounts, registrations, now, logger, cancellationToken);
        }

        var autoApproved = await RegistrationAutoApproval.TryConfirmAsync(
            reg, race, distance, registrations, eventBus, emailSender, logger, cancellationToken, pushNotifier, inbox);

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (autoApproved || reg.RequiresTicketClaim)
        {
            return;
        }

        try
        {
            await emailSender.SendAsync(
                RegistrationEmailTemplates.PaymentReceived(reg, race, distance, paidAmount, paidCurrency),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send payment-received email for registration {RegistrationId}", reg.Id);
        }

        var payPush = EventNotificationTemplates.PaymentReceivedPush(race, distance);
        await RaceNotificationService.SaveInboxFromPushAsync(inbox, reg.UserId, race.Id, payPush, logger, cancellationToken);

        if (pushNotifier is not null)
        {
            try
            {
                await pushNotifier.SendToUserAsync(
                    reg.UserId,
                    payPush,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to send payment-received push for registration {RegistrationId}", reg.Id);
            }
        }
    }

    /// <summary>Không gắn được vé cũng không được làm hỏng lượt ghi nhận thanh toán: «Đăng ký của tôi» sẽ gắn lại sau.</summary>
    private static async Task TryClaimForMemberAsync(
        EventRegistration reg,
        RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts,
        IEventRegistrationRepository registrations,
        DateTime now,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            await TicketAutoClaim.TryClaimAsync(reg, accounts, registrations, now, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not attach registration {RegistrationId} to the member's account.", reg.Id);
        }
    }
}
