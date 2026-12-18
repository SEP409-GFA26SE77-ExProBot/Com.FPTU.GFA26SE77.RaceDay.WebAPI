using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Finance.Application.Refunds;

/// <summary>
/// BTC huỷ giải (2026-12-14) → mỗi vé đã thanh toán có một yêu cầu hoàn 100% tiền vé. Dòng tiền do Manager nắm:
/// VĐV nhập STK trên trang vé (PUT /finance/runner/refunds/{id}/bank-account), Manager duyệt và chuyển khoản
/// bằng VietQR tại /refund-claims (giống khiếu nại lỗi hệ thống). Phí gói giải của BTC không hoàn.
/// </summary>
public sealed class EventCancelledRefundHandler(
    IRefundRequestRepository refunds,
    IPaymentFinancePort payments,
    IFinanceUnitOfWork uow,
    ILogger<EventCancelledRefundHandler> logger) : INotificationHandler<IntegrationEventOccurred>
{
    public const string ReasonPrefix = "[BTC huỷ giải]";

    public async Task Handle(IntegrationEventOccurred notification, CancellationToken cancellationToken)
    {
        if (notification.Event is not RaceEventCancelledIntegrationEvent cancelled)
        {
            return;
        }

        var reason = string.IsNullOrWhiteSpace(cancelled.Reason)
            ? $"{ReasonPrefix} Giải «{cancelled.Name}» bị huỷ — hoàn 100% tiền vé."
            : $"{ReasonPrefix} {cancelled.Reason.Trim()}";
        var created = 0;
        foreach (var registrationId in cancelled.PaidRegistrationIds.Distinct())
        {
            try
            {
                var payment = await payments.GetPaidByRegistrationAsync(registrationId, cancellationToken);
                if (payment is null || payment.Amount <= 0)
                {
                    continue; // vé miễn phí hoặc chưa ghi nhận thanh toán
                }

                if (await RefundPaymentScope.HasOpenAsync(refunds, payment, cancellationToken))
                {
                    continue; // đã có yêu cầu hoàn (retry / khiếu nại trước đó)
                }

                await refunds.AddAsync(RefundRequest.Create(
                    payment.PaymentId,
                    registrationId,
                    cancelled.RaceEventId,
                    payment.UserId,
                    payment.Amount,
                    payment.Amount,
                    100m,
                    reason.Length > 1000 ? reason[..1000] : reason,
                    autoFromOrganizerReject: false,
                    isSystemErrorClaim: true), cancellationToken);
                created++;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Event {EventId} cancelled: failed creating refund for registration {RegistrationId}.",
                    cancelled.RaceEventId, registrationId);
            }
        }

        if (created > 0)
        {
            await uow.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Event {EventId} cancelled: queued {Count} full refunds for Manager approval.",
            cancelled.RaceEventId, created);
    }
}
