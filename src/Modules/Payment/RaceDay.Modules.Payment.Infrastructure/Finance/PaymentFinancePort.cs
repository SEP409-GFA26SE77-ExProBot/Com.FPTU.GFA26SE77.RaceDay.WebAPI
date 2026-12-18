using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Payment.Application;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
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
        if (p is null) return null;
        var payment = Map(p);
        if (p.Purpose != PaymentPurpose.RegistrationGroup) return payment;

        var children = await db.PaymentOrders.AsNoTracking()
            .Where(x => x.ParentPaymentId == p.Id).OrderBy(x => x.OrderCode).ToListAsync(cancellationToken);
        // The parent identifies the whole refund; keep one member as the registration/event anchor.
        return payment with
        {
            RegistrationId = children.FirstOrDefault()?.RegistrationId ?? Guid.Empty,
            GroupItems = children.Select(Map).ToList()
        };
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

    public async Task RecordManualRefundAsync(
        Guid paymentId, Guid refundId, decimal refundAmount, string receiptUrl,
        CancellationToken cancellationToken = default)
    {
        var p = await db.PaymentOrders.Include(x => x.Transactions)
            .FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy payment.");
        var reference = $"manual-refund-{refundId:N}";
        var orders = new List<PaymentOrder> { p };
        if (p.Purpose == PaymentPurpose.RegistrationGroup)
        {
            var children = await db.PaymentOrders.Include(x => x.Transactions)
                .Where(x => x.ParentPaymentId == p.Id).ToListAsync(cancellationToken);
            if (children.Count == 0 || children.Sum(x => x.Amount) != refundAmount || refundAmount != p.Amount)
                throw new DomainException("Số tiền hoàn không khớp với toàn bộ nhóm.");
            orders.AddRange(children);
        }
        foreach (var order in orders)
        {
            Record(order, order == p ? refundAmount : order.Amount);
        }
        // Parent and member transactions are recorded together, including on retries.
        await db.SaveChangesAsync(cancellationToken);

        void Record(PaymentOrder order, decimal amount)
        {
            if (order.Status == PaymentStatus.Refunded)
            {
                var previous = order.Transactions.SingleOrDefault(x => x.TransactionType == "refund"
                    && x.Status == PaymentTransactionStatus.Succeeded);
                if (previous?.GatewayTransactionId != reference || previous.Amount != amount)
                    throw new DomainException("Giao dịch đã được hoàn bằng một lệnh khác. Cần đối soát.");
                using var raw = System.Text.Json.JsonDocument.Parse(previous.RawResponseJson!);
                if (raw.RootElement.GetProperty("receiptUrl").GetString() != receiptUrl)
                    throw new DomainException("Biên nhận không khớp với lần xác nhận trước. Cần đối soát.");
                return;
            }
            var tx = order.MarkRefunded(amount, reference, System.Text.Json.JsonSerializer.Serialize(new
            {
                method = "manual_bank_transfer", refundId, receiptUrl,
                data = new { description = $"Hoàn tiền vé {order.OrderCode}" }
            }));
            db.PaymentTransactions.Add(tx);
        }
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

        // Đơn lẻ (Registration) + đơn cha nhóm (RegistrationGroup, giữ link PayOS chung).
        // Đơn con nhóm không có link PayOS riêng → đi theo đơn cha.
        var query = db.PaymentOrders
            .Where(x => ((x.Purpose == PaymentPurpose.Registration && x.RegistrationId.HasValue)
                         || x.Purpose == PaymentPurpose.RegistrationGroup)
                        && x.ParentPaymentId == null
                        && x.CreatedAtUtc >= lookbackFromUtc
                        && (x.Status == PaymentStatus.Pending || x.Status == PaymentStatus.Expired));

        if (registrationIds is not null)
        {
            if (registrationIds.Count == 0)
            {
                return new PaymentGatewaySyncSummary(payOs.IsMock, 0, 0, 0, []);
            }

            var ids = registrationIds.Distinct().ToArray();
            query = query.Where(x =>
                (x.RegistrationId.HasValue && ids.Contains(x.RegistrationId.Value))
                || (x.Purpose == PaymentPurpose.RegistrationGroup
                    && db.PaymentOrders.Any(c => c.ParentPaymentId == x.Id
                                                 && c.RegistrationId.HasValue
                                                 && ids.Contains(c.RegistrationId.Value))));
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
                    await ExpireGroupChildrenAsync(order, cancellationToken);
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
                await ExpireGroupChildrenAsync(order, cancellationToken);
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

    private async Task ExpireGroupChildrenAsync(PaymentOrder parent, CancellationToken ct)
    {
        if (parent.Purpose != PaymentPurpose.RegistrationGroup)
        {
            return;
        }

        var children = await db.PaymentOrders.Where(c => c.ParentPaymentId == parent.Id).ToListAsync(ct);
        foreach (var child in children)
        {
            child.MarkExpiredOrCancelledWithParent(parent.Status);
        }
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
        p.PaidAtUtc,
        p.ParentPaymentId);
}
