using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Finance.Application.Refunds;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Domain.Ledger;
using RaceDay.Modules.Finance.Domain.Payouts;
using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Finance.Domain.Settings;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Application.Reconciliation;

public sealed record PaymentDiscrepancyDto(
    string Code,
    string Severity,
    Guid EventId,
    string EventName,
    Guid? PaymentId,
    long? OrderCode,
    Guid? RegistrationId,
    string? RunnerName,
    string? RunnerEmail,
    decimal Amount,
    string Currency,
    string PaymentStatus,
    string RegistrationStatus,
    string? RefundStatus,
    string Message,
    bool CanAutoResolveLatePayment);

public sealed record ReconciliationTransactionRowDto(
    Guid PaymentId,
    long OrderCode,
    Guid RegistrationId,
    Guid UserId,
    string RunnerName,
    string RunnerEmail,
    string DistanceName,
    decimal Amount,
    string Currency,
    string PaymentStatus,
    string RegistrationStatus,
    string? RefundStatus,
    string? TransactionReference,
    DateTime CreatedAtUtc,
    DateTime? PaidAtUtc,
    string MatchStatus,
    string? Note);

public sealed record EventReconciliationDto(
    Guid EventId,
    string EventName,
    string EventStatus,
    decimal PayOsPaidTotal,
    decimal PayOsRefundedTotal,
    decimal LedgerGrossRevenue,
    decimal LedgerRefundedTotal,
    int PaidOrderCount,
    int RefundedOrderCount,
    int PendingOrderCount,
    int ExpiredOrderCount,
    int PendingRefundCount,
    decimal PendingRefundAmount,
    int DiscrepancyCount,
    bool IsBalanced,
    DateTime ReconciledAtUtc,
    IReadOnlyList<PaymentDiscrepancyDto> Discrepancies,
    IReadOnlyList<ReconciliationTransactionRowDto> Items,
    int TotalItems,
    int Page,
    int PageSize);

public sealed record PlatformReconciliationDto(
    int TotalEventsChecked,
    int EventsWithDiscrepancies,
    int TotalDiscrepancies,
    int LatePaymentUnhandledCount,
    int PendingRefundClaimsCount,
    decimal TotalGrossRevenue,
    decimal TotalRefunded,
    decimal TotalWithdrawn,
    decimal TotalEscrowHeld,
    IReadOnlyList<PaymentDiscrepancyDto> Discrepancies,
    int TotalDiscrepancyCount,
    int Page,
    int PageSize);

public sealed record ReconciliationRunResultDto(
    bool PayOsMockMode,
    int CheckedGatewayOrders,
    int RecoveredPaidOrders,
    int MarkedExpiredOrders,
    int ReconciledEvents,
    int RemainingDiscrepancies,
    DateTime ExecutedAtUtc);

public sealed record ResolveLatePaymentBody(string Mode = "auto");

public sealed record ResolveLatePaymentResultDto(
    Guid PaymentId,
    Guid RegistrationId,
    string Resolution,
    string Message);

public sealed record SettlementPayoutItemDto(
    Guid Id,
    decimal Amount,
    string Status,
    string? Note,
    string? RejectReason,
    string? ReceiptUrl,
    DateTime CreatedAtUtc,
    DateTime? TransferredAtUtc);

public sealed record EventSettlementDto(
    Guid EventId,
    string EventName,
    Guid OrganizerUserId,
    string OrganizerName,
    string EventStatus,
    DateOnly EventDate,
    string WithdrawPhase,
    string SettlementStatus,
    int TicketsSold,
    decimal GrossRevenue,
    decimal PlatformFeePercent,
    decimal PlatformFeeAmount,
    decimal RefundedTotal,
    int PendingRefundCount,
    decimal PendingRefundAmount,
    decimal NetToOrganizer,
    decimal WithdrawnTotal,
    decimal PayoutPending,
    decimal AvailableToWithdraw,
    decimal EscrowHeld,
    string Currency,
    bool HasDiscrepancy,
    int DiscrepancyCount,
    IReadOnlyList<SettlementPayoutItemDto> Payouts);

public sealed record PagedSettlementsDto(
    IReadOnlyList<EventSettlementDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    decimal TotalGrossRevenue,
    decimal TotalPlatformFee,
    decimal TotalRefunded,
    decimal TotalNetToOrganizer,
    decimal TotalWithdrawn,
    decimal TotalEscrowHeld);

internal static class ReconciliationCore
{
    public static void EnsureAccess(ICurrentUserAccessor currentUser, bool requireAdmin)
    {
        if (requireAdmin)
        {
            if (!currentUser.IsAdmin)
            {
                throw new DomainException("Chỉ Admin mới có quyền thực hiện thao tác này.");
            }

            return;
        }

        if (!currentUser.IsAdmin && !currentUser.IsManager)
        {
            throw new DomainException("Chỉ Manager hoặc Admin mới có quyền thực hiện thao tác này.");
        }
    }

    public static void ValidatePaging(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainException("Trang phải từ 1 và số dòng mỗi trang từ 1 đến 100.");
        }
    }

    public static async Task<(
        EventReconciliationDto Report,
        EventLedger? Ledger,
        IReadOnlyList<RefundRequest> EventRefunds)> AnalyzeEventAsync(
        EventFinanceInfo ev,
        IEventFinanceQuery events,
        IPaymentFinancePort payments,
        IEventLedgerRepository ledgers,
        IRefundRequestRepository refundsRepo,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var regs = await events.ListEventRegistrationsForReconciliationAsync(ev.EventId, ct);
        var regById = regs.ToDictionary(r => r.RegistrationId);
        var paymentOrders = await payments.ListByRegistrationsAsync(regs.Select(r => r.RegistrationId).ToArray(), ct);
        var eventRefunds = await refundsRepo.ListByEventAsync(ev.EventId, ct);
        var refundByPayment = eventRefunds
            .GroupBy(r => r.PaymentId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAtUtc).First());

        var ledger = await ledgers.GetByEventIdAsync(ev.EventId, ct);
        var discrepancies = new List<PaymentDiscrepancyDto>();
        var rows = new List<ReconciliationTransactionRowDto>(paymentOrders.Count);

        var payOsPaidTotal = 0m;
        var payOsRefundedTotal = 0m;
        var paidOrderCount = 0;
        var refundedOrderCount = 0;
        var pendingOrderCount = 0;
        var expiredOrderCount = 0;
        var staleThreshold = DateTime.UtcNow.AddMinutes(-20);

        var paidPaymentByReg = new HashSet<Guid>();

        foreach (var order in paymentOrders)
        {
            regById.TryGetValue(order.RegistrationId, out var reg);
            refundByPayment.TryGetValue(order.PaymentId, out var refund);
            var refundStatus = refund?.Status.ToString().ToLowerInvariant();
            var regStatus = reg?.Status ?? "missing";
            var runnerName = reg?.FullName ?? "—";
            var runnerEmail = reg?.Email ?? "—";
            var distanceName = reg?.DistanceName ?? "—";

            var isPaid = string.Equals(order.Status, "Paid", StringComparison.OrdinalIgnoreCase);
            var isRefunded = string.Equals(order.Status, "Refunded", StringComparison.OrdinalIgnoreCase);
            var isPending = string.Equals(order.Status, "Pending", StringComparison.OrdinalIgnoreCase);
            var isExpired = string.Equals(order.Status, "Expired", StringComparison.OrdinalIgnoreCase);

            if (isPaid)
            {
                paidOrderCount++;
                payOsPaidTotal += order.Amount;
                paidPaymentByReg.Add(order.RegistrationId);
            }
            else if (isRefunded)
            {
                refundedOrderCount++;
                payOsPaidTotal += order.Amount;
                payOsRefundedTotal += refund?.RefundAmount ?? order.Amount;
                paidPaymentByReg.Add(order.RegistrationId);
            }
            else if (isPending)
            {
                pendingOrderCount++;
            }
            else if (isExpired)
            {
                expiredOrderCount++;
            }

            var matchStatus = "matched";
            string? note = null;

            if (isPaid && string.Equals(regStatus, "cancelled", StringComparison.OrdinalIgnoreCase))
            {
                if (refund is null || refund.Status == RefundRequestStatus.Rejected)
                {
                    matchStatus = "mismatch";
                    note = "Thanh toán muộn sau khi hủy giữ chỗ — chưa có yêu cầu hoàn hoặc cần khôi phục";
                    discrepancies.Add(new PaymentDiscrepancyDto(
                        "late_payment_unhandled",
                        "high",
                        ev.EventId,
                        ev.Name,
                        order.PaymentId,
                        order.OrderCode,
                        order.RegistrationId,
                        runnerName,
                        runnerEmail,
                        order.Amount,
                        order.Currency,
                        order.Status.ToLowerInvariant(),
                        regStatus,
                        refundStatus,
                        "PayOS đã thu tiền nhưng đăng ký đang Cancelled và chưa có yêu cầu hoàn tiền.",
                        CanAutoResolveLatePayment: true));
                }
                else
                {
                    matchStatus = "pending_refund";
                    note = refund.Status == RefundRequestStatus.Approved
                        ? "Đã duyệt hoàn — chờ xác nhận chuyển khoản"
                        : "Đã hủy đăng ký — chờ xử lý yêu cầu hoàn tiền";
                    discrepancies.Add(new PaymentDiscrepancyDto(
                        "late_payment_pending_refund",
                        "medium",
                        ev.EventId,
                        ev.Name,
                        order.PaymentId,
                        order.OrderCode,
                        order.RegistrationId,
                        runnerName,
                        runnerEmail,
                        order.Amount,
                        order.Currency,
                        order.Status.ToLowerInvariant(),
                        regStatus,
                        refundStatus,
                        note,
                        CanAutoResolveLatePayment: false));
                }
            }
            else if (isPending && order.CreatedAtUtc < staleThreshold)
            {
                matchStatus = "stale_pending";
                note = "Đơn PayOS quá 20 phút vẫn ở trạng thái Pending — nên chạy đối soát gateway";
                discrepancies.Add(new PaymentDiscrepancyDto(
                    "pending_payment_stuck",
                    "low",
                    ev.EventId,
                    ev.Name,
                    order.PaymentId,
                    order.OrderCode,
                    order.RegistrationId,
                    runnerName,
                    runnerEmail,
                    order.Amount,
                    order.Currency,
                    order.Status.ToLowerInvariant(),
                    regStatus,
                    refundStatus,
                    "Đơn thanh toán quá hạn giữ chỗ nhưng chưa đồng bộ trạng thái cuối từ PayOS.",
                    CanAutoResolveLatePayment: false));
            }

            rows.Add(new ReconciliationTransactionRowDto(
                order.PaymentId,
                order.OrderCode,
                order.RegistrationId,
                order.UserId,
                runnerName,
                runnerEmail,
                distanceName,
                order.Amount,
                order.Currency,
                order.Status.ToLowerInvariant(),
                regStatus,
                refundStatus,
                order.TransactionReference,
                order.CreatedAtUtc,
                order.PaidAtUtc,
                matchStatus,
                note));
        }

        foreach (var reg in regs.Where(r =>
                     r.QuotedAmount > 0
                     && r.Status is "pending_approval" or "confirmed" or "finished"
                     && !paidPaymentByReg.Contains(r.RegistrationId)))
        {
            discrepancies.Add(new PaymentDiscrepancyDto(
                "paid_registration_missing_payment",
                "high",
                ev.EventId,
                ev.Name,
                null,
                null,
                reg.RegistrationId,
                reg.FullName,
                reg.Email,
                reg.QuotedAmount,
                "VND",
                "missing",
                reg.Status,
                null,
                "Đăng ký đã vào trạng thái hợp lệ (có thu phí) nhưng không tìm thấy PaymentOrder Paid/Refunded.",
                CanAutoResolveLatePayment: false));
        }

        var ledgerGross = ledger?.GrossRevenue ?? 0m;
        var ledgerRefunded = ledger?.RefundedTotal ?? 0m;
        var ledgerTickets = ledger?.TicketsSold ?? 0;

        if (ledgerGross != payOsPaidTotal || ledgerTickets != paidOrderCount)
        {
            discrepancies.Add(new PaymentDiscrepancyDto(
                "ledger_drift",
                "medium",
                ev.EventId,
                ev.Name,
                null,
                null,
                null,
                null,
                null,
                Math.Abs(payOsPaidTotal - ledgerGross),
                "VND",
                "drift",
                "summary",
                null,
                $"Sổ cái giải (vé={ledgerTickets}, gộp={ledgerGross:N0}₫) lệch với PayOS (vé={paidOrderCount}, gộp={payOsPaidTotal:N0}₫). Bấm Đối soát để đồng bộ.",
                CanAutoResolveLatePayment: false));
        }

        var pendingRefunds = eventRefunds
            .Where(r => r.Status is RefundRequestStatus.Requested or RefundRequestStatus.Processing or RefundRequestStatus.Approved)
            .ToList();

        var totalItems = rows.Count;
        var pagedItems = rows
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var report = new EventReconciliationDto(
            ev.EventId,
            ev.Name,
            LedgerCalculator.ToDto(
                ledger ?? EventLedger.Create(ev.EventId, ev.OrganizerUserId, ev.Name, "VND"),
                PlatformFinanceSettings.CreateDefault(),
                ev).EventStatus,
            payOsPaidTotal,
            payOsRefundedTotal,
            ledgerGross,
            ledgerRefunded,
            paidOrderCount,
            refundedOrderCount,
            pendingOrderCount,
            expiredOrderCount,
            pendingRefunds.Count,
            pendingRefunds.Sum(r => r.RefundAmount),
            discrepancies.Count,
            discrepancies.Count == 0,
            DateTime.UtcNow,
            discrepancies,
            pagedItems,
            totalItems,
            page,
            pageSize);

        return (report, ledger, eventRefunds);
    }

    public static EventSettlementDto BuildSettlementDto(
        EventFinanceInfo ev,
        EventLedger? ledger,
        PlatformFinanceSettings settings,
        IReadOnlyList<PayoutRequest> payouts,
        IReadOnlyList<RefundRequest> refunds,
        int discrepancyCount)
    {
        var effectiveLedger = ledger ?? EventLedger.Create(ev.EventId, ev.OrganizerUserId, ev.Name, "VND");
        var ledgerDto = LedgerCalculator.ToDto(effectiveLedger, settings, ev);
        var pendingRefunds = refunds
            .Where(r => r.Status is RefundRequestStatus.Requested or RefundRequestStatus.Processing or RefundRequestStatus.Approved)
            .ToList();

        var settlementStatus = ResolveSettlementStatus(
            ledgerDto,
            payouts,
            pendingRefunds.Count,
            discrepancyCount);

        var payoutItems = payouts
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => new SettlementPayoutItemDto(
                p.Id,
                p.Amount,
                p.Status.ToString().ToLowerInvariant(),
                p.Note,
                p.RejectReason,
                p.ReceiptUrl,
                p.CreatedAtUtc,
                p.TransferredAtUtc))
            .ToList();

        return new EventSettlementDto(
            ev.EventId,
            ev.Name,
            ev.OrganizerUserId,
            ev.AccountHolder ?? ev.Name,
            ledgerDto.EventStatus,
            ev.EventDate,
            ledgerDto.WithdrawPhase,
            settlementStatus,
            ledgerDto.TicketsSold,
            ledgerDto.GrossRevenue,
            ledgerDto.PlatformFeePercent,
            ledgerDto.PlatformFeeAmount,
            ledgerDto.RefundedTotal,
            pendingRefunds.Count,
            pendingRefunds.Sum(r => r.RefundAmount),
            ledgerDto.NetToOrganizer,
            ledgerDto.WithdrawnTotal,
            ledgerDto.PayoutPending,
            ledgerDto.AvailableToWithdraw,
            ledgerDto.EscrowHeld,
            ledgerDto.Currency,
            discrepancyCount > 0,
            discrepancyCount,
            payoutItems);
    }

    internal static string ResolveSettlementStatus(
        EventLedgerDto ledgerDto,
        IReadOnlyList<PayoutRequest> payouts,
        int pendingRefundCount,
        int discrepancyCount)
    {
        if (payouts.Any(p => p.Status is PayoutRequestStatus.Pending or PayoutRequestStatus.Approved)
            || ledgerDto.PayoutPending > 0)
        {
            return "payout_in_progress";
        }

        if (ledgerDto.WithdrawPhase == LedgerCalculator.PhaseFinal)
        {
            if (ledgerDto.EscrowHeld <= 0 && pendingRefundCount == 0 && discrepancyCount == 0)
            {
                return ledgerDto.GrossRevenue > 0 ? "settled" : "no_revenue";
            }

            return "awaiting_settlement";
        }

        return ledgerDto.WithdrawPhase == LedgerCalculator.PhaseAdvance
            ? "advance_open"
            : "accumulating";
    }
}

// ── Organizer Queries / Commands ─────────────────────────────────────────────

public sealed record GetOrganizerEventReconciliationQuery(
    Guid EventId,
    int Page = 1,
    int PageSize = 20) : IRequest<EventReconciliationDto>;

public sealed class GetOrganizerEventReconciliationQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IRefundRequestRepository refunds,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetOrganizerEventReconciliationQuery, EventReconciliationDto>
{
    public async Task<EventReconciliationDto> Handle(
        GetOrganizerEventReconciliationQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.ValidatePaging(request.Page, request.PageSize);
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var ev = await events.GetEventAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && ev.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
            ev, events, payments, ledgers, refunds, request.Page, request.PageSize, cancellationToken);
        return report;
    }
}

public sealed record ReconcileOrganizerEventCommand(Guid EventId) : IRequest<EventReconciliationDto>;

public sealed class ReconcileOrganizerEventCommandHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IRefundRequestRepository refunds,
    IFinanceUnitOfWork uow,
    ILogger<ReconcileOrganizerEventCommandHandler> logger,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ReconcileOrganizerEventCommand, EventReconciliationDto>
{
    public async Task<EventReconciliationDto> Handle(
        ReconcileOrganizerEventCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var ev = await events.GetEventAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && ev.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var regs = await events.ListEventRegistrationsForReconciliationAsync(request.EventId, cancellationToken);
        await payments.SyncPendingOrExpiredWithGatewayAsync(
            regs.Select(r => r.RegistrationId).ToArray(),
            DateTime.UtcNow.AddDays(-30),
            100,
            cancellationToken);

        await EventLedgerReconciler.ReconcileAsync(
            ev.EventId, ev, ledgers, events, payments, uow, logger, cancellationToken);

        var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
            ev, events, payments, ledgers, refunds, 1, 20, cancellationToken);
        return report;
    }
}

public sealed record GetOrganizerEventSettlementQuery(Guid EventId) : IRequest<EventSettlementDto>;

public sealed class GetOrganizerEventSettlementQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    IFinanceUnitOfWork uow,
    ILogger<GetOrganizerEventSettlementQueryHandler> logger,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetOrganizerEventSettlementQuery, EventSettlementDto>
{
    public async Task<EventSettlementDto> Handle(
        GetOrganizerEventSettlementQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var ev = await events.GetEventAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && ev.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var ledger = await EventLedgerReconciler.ReconcileAsync(
            ev.EventId, ev, ledgers, events, payments, uow, logger, cancellationToken);
        var settings = await settingsRepo.GetAsync(cancellationToken);
        var eventPayouts = await payouts.ListByOrganizerAsync(ev.OrganizerUserId, ev.EventId, cancellationToken);
        var (report, _, eventRefunds) = await ReconciliationCore.AnalyzeEventAsync(
            ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);

        return ReconciliationCore.BuildSettlementDto(
            ev, ledger, settings, eventPayouts, eventRefunds, report.DiscrepancyCount);
    }
}

public sealed record ListOrganizerSettlementsQuery(int Page = 1, int PageSize = 20)
    : IRequest<PagedSettlementsDto>;

public sealed class ListOrganizerSettlementsQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ListOrganizerSettlementsQuery, PagedSettlementsDto>
{
    public async Task<PagedSettlementsDto> Handle(
        ListOrganizerSettlementsQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.ValidatePaging(request.Page, request.PageSize);
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var evList = await events.ListByOrganizerAsync(userId, cancellationToken);
        var settings = await settingsRepo.GetAsync(cancellationToken);
        var allLedgers = (await ledgers.ListByOrganizerAsync(userId, cancellationToken))
            .ToDictionary(l => l.EventId);
        var allPayouts = (await payouts.ListByOrganizerAsync(userId, null, cancellationToken))
            .GroupBy(p => p.EventId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<PayoutRequest>)g.ToList());

        var rows = new List<EventSettlementDto>(evList.Count);
        foreach (var ev in evList)
        {
            allLedgers.TryGetValue(ev.EventId, out var ledger);
            allPayouts.TryGetValue(ev.EventId, out var eventPayouts);
            var (report, _, eventRefunds) = await ReconciliationCore.AnalyzeEventAsync(
                ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);
            rows.Add(ReconciliationCore.BuildSettlementDto(
                ev, ledger, settings, eventPayouts ?? [], eventRefunds, report.DiscrepancyCount));
        }

        var paged = rows.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList();
        return new PagedSettlementsDto(
            paged,
            rows.Count,
            request.Page,
            request.PageSize,
            rows.Sum(x => x.GrossRevenue),
            rows.Sum(x => x.PlatformFeeAmount),
            rows.Sum(x => x.RefundedTotal),
            rows.Sum(x => x.NetToOrganizer),
            rows.Sum(x => x.WithdrawnTotal),
            rows.Sum(x => x.EscrowHeld));
    }
}

// ── Admin & Manager Queries / Commands ───────────────────────────────────────

public sealed record GetPlatformReconciliationQuery(
    Guid? EventId = null,
    bool OnlyMismatches = false,
    int Page = 1,
    int PageSize = 20,
    bool RequireAdmin = false) : IRequest<PlatformReconciliationDto>;

public sealed class GetPlatformReconciliationQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetPlatformReconciliationQuery, PlatformReconciliationDto>
{
    public async Task<PlatformReconciliationDto> Handle(
        GetPlatformReconciliationQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);
        ReconciliationCore.ValidatePaging(request.Page, request.PageSize);
        var settings = await settingsRepo.GetAsync(cancellationToken);

        var targetEvents = request.EventId is Guid eid
            ? ((await events.GetEventAsync(eid, cancellationToken)) is { } single
                ? new[] { single }
                : Array.Empty<EventFinanceInfo>())
            : (await events.ListAllEventsAsync(cancellationToken)).ToArray();

        var allLedgers = (await ledgers.ListAllAsync(cancellationToken)).ToDictionary(l => l.EventId);
        var allDiscrepancies = new List<PaymentDiscrepancyDto>();
        var eventsWithIssues = 0;
        var pendingRefundClaims = 0;

        foreach (var ev in targetEvents)
        {
            var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
                ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);
            if (report.DiscrepancyCount > 0)
            {
                eventsWithIssues++;
                allDiscrepancies.AddRange(report.Discrepancies);
            }

            pendingRefundClaims += report.PendingRefundCount;
        }

        if (request.OnlyMismatches)
        {
            allDiscrepancies = allDiscrepancies
                .Where(d => d.Severity is "high" or "medium")
                .ToList();
        }

        var totalDiscrepancyCount = allDiscrepancies.Count;
        var paged = allDiscrepancies
            .OrderByDescending(d => d.Severity == "high")
            .ThenByDescending(d => d.Severity == "medium")
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToList();

        var ledgersInScope = targetEvents
            .Where(ev => allLedgers.ContainsKey(ev.EventId))
            .Select(ev => allLedgers[ev.EventId])
            .ToList();

        return new PlatformReconciliationDto(
            targetEvents.Length,
            eventsWithIssues,
            totalDiscrepancyCount,
            allDiscrepancies.Count(d => d.Code == "late_payment_unhandled"),
            pendingRefundClaims,
            ledgersInScope.Sum(l => l.GrossRevenue),
            ledgersInScope.Sum(l => l.RefundedTotal),
            ledgersInScope.Sum(l => l.WithdrawnTotal),
            ledgersInScope.Sum(l => l.EscrowHeld(settings.PlatformFeePercent)),
            paged,
            totalDiscrepancyCount,
            request.Page,
            request.PageSize);
    }
}

public sealed record GetPlatformEventReconciliationQuery(
    Guid EventId,
    int Page = 1,
    int PageSize = 20,
    bool RequireAdmin = false) : IRequest<EventReconciliationDto>;

public sealed class GetPlatformEventReconciliationQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IRefundRequestRepository refunds,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetPlatformEventReconciliationQuery, EventReconciliationDto>
{
    public async Task<EventReconciliationDto> Handle(
        GetPlatformEventReconciliationQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);
        ReconciliationCore.ValidatePaging(request.Page, request.PageSize);

        var ev = await events.GetEventAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
            ev, events, payments, ledgers, refunds, request.Page, request.PageSize, cancellationToken);
        return report;
    }
}

public sealed record RunPaymentReconciliationCommand(
    Guid? EventId = null,
    int LookbackDays = 30,
    bool RequireAdmin = false) : IRequest<ReconciliationRunResultDto>;

public sealed class RunPaymentReconciliationCommandValidator : AbstractValidator<RunPaymentReconciliationCommand>
{
    public RunPaymentReconciliationCommandValidator()
        => RuleFor(x => x.LookbackDays).InclusiveBetween(1, 365);
}

public sealed class RunPaymentReconciliationCommandHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IRefundRequestRepository refunds,
    IFinanceUnitOfWork uow,
    ILogger<RunPaymentReconciliationCommandHandler> logger,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<RunPaymentReconciliationCommand, ReconciliationRunResultDto>
{
    public async Task<ReconciliationRunResultDto> Handle(
        RunPaymentReconciliationCommand request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);

        var targetEvents = request.EventId is Guid eid
            ? ((await events.GetEventAsync(eid, cancellationToken)) is { } single
                ? new[] { single }
                : throw new DomainException("Không tìm thấy giải."))
            : (await events.ListAllEventsAsync(cancellationToken)).ToArray();

        IReadOnlyList<Guid>? regIds = null;
        if (request.EventId is Guid filterEventId)
        {
            var regs = await events.ListEventRegistrationsForReconciliationAsync(filterEventId, cancellationToken);
            regIds = regs.Select(r => r.RegistrationId).ToArray();
        }

        var lookback = DateTime.UtcNow.AddDays(-request.LookbackDays);
        var sync = await payments.SyncPendingOrExpiredWithGatewayAsync(
            regIds, lookback, 200, cancellationToken);

        var remainingDiscrepancies = 0;
        foreach (var ev in targetEvents)
        {
            await EventLedgerReconciler.ReconcileAsync(
                ev.EventId, ev, ledgers, events, payments, uow, logger, cancellationToken);
            var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
                ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);
            remainingDiscrepancies += report.DiscrepancyCount;
        }

        return new ReconciliationRunResultDto(
            sync.IsMock,
            sync.CheckedCount,
            sync.RecoveredPaidCount,
            sync.MarkedExpiredCount,
            targetEvents.Length,
            remainingDiscrepancies,
            DateTime.UtcNow);
    }
}

public sealed record ResolveLatePaymentCommand(
    Guid PaymentId,
    string Mode = "auto",
    bool RequireAdmin = false) : IRequest<ResolveLatePaymentResultDto>;

public sealed class ResolveLatePaymentCommandValidator : AbstractValidator<ResolveLatePaymentCommand>
{
    public ResolveLatePaymentCommandValidator()
        => RuleFor(x => x.Mode).Must(m => m is "auto" or "refund")
            .WithMessage("Mode chỉ chấp nhận 'auto' hoặc 'refund'.");
}

public sealed class ResolveLatePaymentCommandHandler(
    IPaymentFinancePort payments,
    IEventFinanceQuery events,
    IRegistrationCapacityPort capacity,
    IRefundRequestRepository refunds,
    IFinanceUnitOfWork uow,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ResolveLatePaymentCommand, ResolveLatePaymentResultDto>
{
    public async Task<ResolveLatePaymentResultDto> Handle(
        ResolveLatePaymentCommand request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);

        var payment = await payments.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy payment.");
        if (!string.Equals(payment.Status, "Paid", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Chỉ xử lý được giao dịch đã ở trạng thái Paid.");
        }

        var reg = await events.GetRegistrationAsync(payment.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký gắn với payment.");
        if (!string.Equals(reg.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException($"Đăng ký đang ở trạng thái {reg.Status}, không phải trường hợp thanh toán muộn bị hủy.");
        }

        if (await refunds.HasOpenForPaymentAsync(payment.PaymentId, cancellationToken))
        {
            throw new DomainException("Giao dịch này đã có yêu cầu hoàn tiền đang mở.");
        }

        if (string.Equals(request.Mode, "auto", StringComparison.OrdinalIgnoreCase)
            && await capacity.TryRestoreLateRegistrationAsync(reg.RegistrationId, cancellationToken))
        {
            return new ResolveLatePaymentResultDto(
                payment.PaymentId,
                reg.RegistrationId,
                "restored",
                "Cự ly còn slot — đã khôi phục đơn đăng ký từ trạng thái Cancelled.");
        }

        var reason = $"{LatePaymentRefundHandler.LatePaymentReasonPrefix} Đối soát phát hiện thanh toán muộn sau khi giữ chỗ hết hạn — tạo yêu cầu hoàn 100% chờ Manager duyệt.";
        var refund = RefundRequest.Create(
            payment.PaymentId,
            reg.RegistrationId,
            reg.EventId,
            payment.UserId,
            payment.Amount,
            payment.Amount,
            100m,
            reason,
            autoFromOrganizerReject: false,
            isSystemErrorClaim: true);
        await refunds.AddAsync(refund, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);

        return new ResolveLatePaymentResultDto(
            payment.PaymentId,
            reg.RegistrationId,
            "refund_requested",
            "Không thể khôi phục (hết slot hoặc giải đã đóng) — đã tạo yêu cầu hoàn tiền 100% chờ Manager duyệt.");
    }
}

public sealed record ListPlatformSettlementsQuery(
    string? Status = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20,
    bool RequireAdmin = false) : IRequest<PagedSettlementsDto>;

public sealed class ListPlatformSettlementsQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ListPlatformSettlementsQuery, PagedSettlementsDto>
{
    public async Task<PagedSettlementsDto> Handle(
        ListPlatformSettlementsQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);
        ReconciliationCore.ValidatePaging(request.Page, request.PageSize);

        var rows = await BuildAllSettlementRowsAsync(
            request.Status, request.Search, events, payments, ledgers, payouts, refunds, settingsRepo, cancellationToken);

        var paged = rows
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToList();

        return new PagedSettlementsDto(
            paged,
            rows.Count,
            request.Page,
            request.PageSize,
            rows.Sum(x => x.GrossRevenue),
            rows.Sum(x => x.PlatformFeeAmount),
            rows.Sum(x => x.RefundedTotal),
            rows.Sum(x => x.NetToOrganizer),
            rows.Sum(x => x.WithdrawnTotal),
            rows.Sum(x => x.EscrowHeld));
    }

    internal static async Task<List<EventSettlementDto>> BuildAllSettlementRowsAsync(
        string? statusFilter,
        string? search,
        IEventFinanceQuery events,
        IPaymentFinancePort payments,
        IEventLedgerRepository ledgers,
        IPayoutRequestRepository payouts,
        IRefundRequestRepository refunds,
        IPlatformFinanceSettingsRepository settingsRepo,
        CancellationToken cancellationToken)
    {
        var allEvents = await events.ListAllEventsAsync(cancellationToken);
        var settings = await settingsRepo.GetAsync(cancellationToken);
        var ledgerByEvent = (await ledgers.ListAllAsync(cancellationToken)).ToDictionary(l => l.EventId);
        var payoutsByEvent = (await payouts.ListAllAsync(cancellationToken))
            .GroupBy(p => p.EventId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<PayoutRequest>)g.ToList());
        var refundsByEvent = (await refunds.ListAllAsync(cancellationToken))
            .GroupBy(r => r.EventId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<RefundRequest>)g.ToList());

        var rows = new List<EventSettlementDto>(allEvents.Count);
        foreach (var ev in allEvents)
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                var matchesName = ev.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || (ev.AccountHolder?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
                if (!matchesName)
                {
                    continue;
                }
            }

            ledgerByEvent.TryGetValue(ev.EventId, out var ledger);
            payoutsByEvent.TryGetValue(ev.EventId, out var eventPayouts);
            refundsByEvent.TryGetValue(ev.EventId, out var eventRefunds);

            var (report, _, _) = await ReconciliationCore.AnalyzeEventAsync(
                ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);

            var dto = ReconciliationCore.BuildSettlementDto(
                ev,
                ledger,
                settings,
                eventPayouts ?? [],
                eventRefunds ?? [],
                report.DiscrepancyCount);

            if (!string.IsNullOrWhiteSpace(statusFilter)
                && !string.Equals(statusFilter, "all", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(dto.SettlementStatus, statusFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            rows.Add(dto);
        }

        return rows;
    }
}

public sealed record GetPlatformEventSettlementQuery(
    Guid EventId,
    bool RequireAdmin = false) : IRequest<EventSettlementDto>;

public sealed class GetPlatformEventSettlementQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetPlatformEventSettlementQuery, EventSettlementDto>
{
    public async Task<EventSettlementDto> Handle(
        GetPlatformEventSettlementQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);
        var ev = await events.GetEventAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var settings = await settingsRepo.GetAsync(cancellationToken);
        var ledger = await ledgers.GetByEventIdAsync(ev.EventId, cancellationToken);
        var eventPayouts = await payouts.ListByOrganizerAsync(ev.OrganizerUserId, ev.EventId, cancellationToken);
        var (report, _, eventRefunds) = await ReconciliationCore.AnalyzeEventAsync(
            ev, events, payments, ledgers, refunds, 1, 1, cancellationToken);

        return ReconciliationCore.BuildSettlementDto(
            ev, ledger, settings, eventPayouts, eventRefunds, report.DiscrepancyCount);
    }
}

public sealed record ExportSettlementsCsvQuery(
    string? Status = null,
    string? Search = null,
    bool RequireAdmin = false) : IRequest<byte[]>;

public sealed class ExportSettlementsCsvQueryHandler(
    IEventFinanceQuery events,
    IPaymentFinancePort payments,
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IRefundRequestRepository refunds,
    IPlatformFinanceSettingsRepository settingsRepo,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ExportSettlementsCsvQuery, byte[]>
{
    public async Task<byte[]> Handle(
        ExportSettlementsCsvQuery request,
        CancellationToken cancellationToken)
    {
        ReconciliationCore.EnsureAccess(currentUser, request.RequireAdmin);
        var rows = await ListPlatformSettlementsQueryHandler.BuildAllSettlementRowsAsync(
            request.Status, request.Search, events, payments, ledgers, payouts, refunds, settingsRepo, cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("EventId,EventName,Organizer,EventDate,EventStatus,WithdrawPhase,SettlementStatus,TicketsSold,GrossRevenue,PlatformFeeAmount,RefundedTotal,PendingRefundAmount,NetToOrganizer,WithdrawnTotal,PayoutPending,EscrowHeld,DiscrepancyCount,Currency");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                CsvCell(r.EventId.ToString()),
                CsvCell(r.EventName),
                CsvCell(r.OrganizerName),
                CsvCell(r.EventDate.ToString("yyyy-MM-dd")),
                CsvCell(r.EventStatus),
                CsvCell(r.WithdrawPhase),
                CsvCell(r.SettlementStatus),
                r.TicketsSold,
                r.GrossRevenue.ToString("0.##"),
                r.PlatformFeeAmount.ToString("0.##"),
                r.RefundedTotal.ToString("0.##"),
                r.PendingRefundAmount.ToString("0.##"),
                r.NetToOrganizer.ToString("0.##"),
                r.WithdrawnTotal.ToString("0.##"),
                r.PayoutPending.ToString("0.##"),
                r.EscrowHeld.ToString("0.##"),
                r.DiscrepancyCount,
                CsvCell(r.Currency)));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var bytes = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);
        return bytes;
    }

    private static string CsvCell(string? raw)
    {
        var value = (raw ?? string.Empty).Replace("\"", "\"\"");
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return $"\"{value}\"";
    }
}
