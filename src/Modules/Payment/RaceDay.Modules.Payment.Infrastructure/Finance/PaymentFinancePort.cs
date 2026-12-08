using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Payment.Application;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
using RaceDay.Modules.Payment.Infrastructure.PayOs;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Payment.Infrastructure.Finance;

public sealed class PaymentFinancePort(
    PaymentDbContext db,
    IPayOsGateway payOs,
    IMediator mediator,
    IConfiguration configuration,
    ILogger<PaymentFinancePort> logger) : IPaymentFinancePort
{
    public async Task<PaymentFinanceInfo?> GetByIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        var p = await db.PaymentOrders.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);
        return p is null ? null : Map(p);
    }

    public async Task<PaymentFinanceInfo?> GetPaidByRegistrationAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var p = await db.PaymentOrders.AsNoTracking()
            .Where(x => x.RegistrationId == registrationId && x.Status == PaymentStatus.Paid)
            .OrderByDescending(x => x.PaidAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        return p is null ? null : Map(p);
    }

    public async Task<PaymentFinanceInfo?> GetSettledByRegistrationAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var p = await db.PaymentOrders.AsNoTracking()
            .Where(x => x.RegistrationId == registrationId
                        && (x.Status == PaymentStatus.Paid || x.Status == PaymentStatus.Refunded))
            .OrderByDescending(x => x.PaidAtUtc ?? x.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        return p is null ? null : Map(p);
    }

    public async Task MarkRefundedAsync(
        Guid paymentId,
        decimal refundAmount,
        CancellationToken cancellationToken = default)
    {
        var p = await db.PaymentOrders
                    .Include(x => x.Transactions)
                    .FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken)
                ?? throw new DomainException("Không tìm thấy payment.");

        if (p.Status == PaymentStatus.Refunded)
        {
            return;
        }

        if (p.Status != PaymentStatus.Paid)
        {
            throw new DomainException("Chỉ hoàn được payment đã thanh toán.");
        }

        var amountVnd = (int)Math.Round(refundAmount, MidpointRounding.AwayFromZero);
        if (amountVnd <= 0)
        {
            throw new DomainException("Số tiền hoàn phải > 0.");
        }

        var chargeRaw = p.Transactions
            .Where(t => string.Equals(t.TransactionType, "charge", StringComparison.OrdinalIgnoreCase)
                        && t.Status == PaymentTransactionStatus.Succeeded)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => t.RawResponseJson)
            .FirstOrDefault();

        var (bin, account) = PayOsGateway.TryExtractCounterAccount(chargeRaw);

        var gatewayResult = await payOs.RefundAsync(
            new PayOsRefundRequest(
                p.Id,
                p.OrderCode,
                amountVnd,
                $"Hoan RD {p.OrderCode}",
                bin,
                account,
                chargeRaw),
            cancellationToken);

        var tx = p.MarkRefunded(refundAmount, gatewayResult.PayoutId, gatewayResult.RawResponseJson);
        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Payment {PaymentId} marked Refunded via PayOS {Mode} payoutId={PayoutId} amount={Amount}",
            paymentId,
            gatewayResult.IsMock ? "mock" : "live",
            gatewayResult.PayoutId,
            refundAmount);
    }

    public async Task<IReadOnlyList<PaymentReconcileInfo>> ListByRegistrationsAsync(
        IReadOnlyList<Guid> registrationIds,
        CancellationToken cancellationToken = default)
    {
        if (registrationIds.Count == 0)
        {
            return [];
        }

        var ids = registrationIds.Distinct().ToArray();
        var orders = await db.PaymentOrders.AsNoTracking()
            .Include(x => x.Transactions)
            .Where(x => x.Purpose == PaymentPurpose.Registration
                        && x.RegistrationId.HasValue
                        && ids.Contains(x.RegistrationId.Value))
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return orders.Select(MapReconcile).ToList();
    }

    public async Task<PaymentGatewaySyncSummary> SyncPendingOrExpiredWithGatewayAsync(
        IReadOnlyList<Guid>? registrationIds,
        DateTime lookbackFromUtc,
        int maxOrdersToCheck,
        CancellationToken cancellationToken = default)
    {
        var ttl = CheckoutPendingGuard.ResolveTtlMinutes(configuration);
        var limit = Math.Clamp(maxOrdersToCheck, 1, 200);

        var query = db.PaymentOrders
            .Where(x => x.Purpose == PaymentPurpose.Registration
                        && x.RegistrationId.HasValue
                        && x.CreatedAtUtc >= lookbackFromUtc
                        && (x.Status == PaymentStatus.Pending || x.Status == PaymentStatus.Expired));

        if (registrationIds is not null)
        {
            if (registrationIds.Count == 0)
            {
                return new PaymentGatewaySyncSummary(payOs.IsMock, 0, 0, 0, []);
            }

            var ids = registrationIds.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.RegistrationId!.Value));
        }

        var candidates = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var checkedCount = 0;
        var recoveredOrderCodes = new List<long>();
        var markedExpired = 0;

        foreach (var order in candidates)
        {
            checkedCount++;
            if (payOs.IsMock)
            {
                if (order.Status == PaymentStatus.Pending && CheckoutPendingGuard.IsLocallyExpired(order, ttl))
                {
                    order.MarkExpired();
                    markedExpired++;
                }

                continue;
            }

            PayOsPaymentLinkInfo? info;
            try
            {
                info = await payOs.GetPaymentLinkAsync(order.OrderCode, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "PayOS reconcile check failed for orderCode {OrderCode}", order.OrderCode);
                continue;
            }

            if (info is null)
            {
                continue;
            }

            if (CheckoutPendingGuard.IsPaidPayOsStatus(info.Status))
            {
                await mediator.Send(
                    new ConfirmPaymentPaidCommand(order.Id, order.OrderCode, info.PaymentLinkId, info.RawJson),
                    cancellationToken);
                recoveredOrderCodes.Add(order.OrderCode);
            }
            else if (order.Status == PaymentStatus.Pending
                     && (CheckoutPendingGuard.IsTerminalPayOsStatus(info.Status)
                         || CheckoutPendingGuard.IsLocallyExpired(order, ttl)))
            {
                order.MarkExpired();
                markedExpired++;
            }
        }

        if (markedExpired > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return new PaymentGatewaySyncSummary(
            payOs.IsMock,
            checkedCount,
            recoveredOrderCodes.Count,
            markedExpired,
            recoveredOrderCodes);
    }

    private static PaymentReconcileInfo MapReconcile(PaymentOrder p) => new(
        p.Id,
        p.RegistrationId ?? Guid.Empty,
        p.UserId,
        p.OrderCode,
        p.Amount,
        p.Currency,
        p.Status.ToString(),
        p.PaymentGateway,
        p.TransactionReference,
        p.PaidAtUtc,
        p.CreatedAtUtc,
        p.UpdatedAtUtc,
        p.Transactions.Any(t => string.Equals(t.TransactionType, "charge", StringComparison.OrdinalIgnoreCase)
                                && t.Status == PaymentTransactionStatus.Succeeded),
        p.Transactions.Any(t => string.Equals(t.TransactionType, "refund", StringComparison.OrdinalIgnoreCase)
                                && t.Status == PaymentTransactionStatus.Succeeded));

    private static PaymentFinanceInfo Map(PaymentOrder p) => new(
        p.Id,
        p.RegistrationId ?? Guid.Empty,
        p.UserId,
        p.Amount,
        p.Currency,
        p.Status.ToString(),
        p.PaidAtUtc);
}
