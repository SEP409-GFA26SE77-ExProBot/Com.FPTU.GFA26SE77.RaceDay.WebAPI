using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Finance.Application.Reconciliation;
using RaceDay.Modules.Finance.Application.Refunds;
using RaceDay.Modules.Finance.Domain.Ledger;
using RaceDay.Modules.Finance.Domain.Payouts;
using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Finance.Domain.Settings;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.UnitTests;

public sealed class ReconciliationAndLateRefundTests
{
    [Fact]
    public async Task LatePaymentRefundHandler_Creates_Pending_Manager_Claim_And_Is_Idempotent()
    {
        var refunds = new InMemoryRefundRepo();
        var uow = new StubFinanceUow();
        var handler = new LatePaymentRefundHandler(refunds, uow, NullLogger<LatePaymentRefundHandler>.Instance);

        var evt = new LatePaymentRefundRequiredIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            450_000m,
            "VND",
            "[Thanh toán muộn] Hết slot");

        await handler.Handle(new IntegrationEventOccurred(evt), default);
        await handler.Handle(new IntegrationEventOccurred(evt), default);

        Assert.Single(refunds.Items);
        var created = refunds.Items[0];
        Assert.True(created.IsSystemErrorClaim);
        Assert.Equal(RefundRequestStatus.Requested, created.Status);
        Assert.Equal(450_000m, created.RefundAmount);
        Assert.Equal(100m, created.RefundPercent);
    }

    [Fact]
    public async Task OrganizerReconciliation_Detects_UnhandledLatePayment_And_LedgerDrift()
    {
        var organizerId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var regId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var ev = new EventFinanceInfo(
            eventId, "HCM Run", organizerId, "RegistrationOpen",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), new TimeOnly(6, 0),
            "BTC", "123", "VCB", null, null);

        var eventQuery = new FakeEventFinanceQuery(
            [ev],
            [new EventRegistrationReconcileInfo(regId, eventId, Guid.NewGuid(), "10K", Guid.NewGuid(), "Runner A", "a@test.vn", "cancelled", null, 500_000m, DateTime.UtcNow)]);

        var paymentPort = new FakePaymentFinancePort([
            new PaymentReconcileInfo(paymentId, regId, Guid.NewGuid(), 12345, 500_000m, "VND", "Paid", "PayOS", "gw-1", DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);

        var ledgers = new InMemoryLedgerRepo();
        var refunds = new InMemoryRefundRepo();
        var user = new StubUser(organizerId, isAdmin: false, isManager: false);

        var handler = new GetOrganizerEventReconciliationQueryHandler(
            eventQuery, paymentPort, ledgers, refunds, user);

        var report = await handler.Handle(new GetOrganizerEventReconciliationQuery(eventId), default);

        Assert.False(report.IsBalanced);
        Assert.Equal(2, report.DiscrepancyCount);
        Assert.Contains(report.Discrepancies, d => d.Code == "late_payment_unhandled" && d.CanAutoResolveLatePayment);
        Assert.Contains(report.Discrepancies, d => d.Code == "ledger_drift");
    }

    [Fact]
    public async Task ResolveLatePayment_CreatesRefund_When_RestoreFails()
    {
        var managerId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var regId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var ev = new EventFinanceInfo(
            eventId, "Hue Run", Guid.NewGuid(), "RegistrationOpen",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(15)), null, null, null, null, null, null);
        var regInfo = new RegistrationFinanceInfo(
            regId, eventId, Guid.NewGuid(), userId, "cancelled", "Hue Run", ev.OrganizerUserId,
            "RegistrationOpen", ev.EventDate, null, "Runner B", "b@test.vn", null);

        var paymentPort = new FakePaymentFinancePort([
            new PaymentReconcileInfo(paymentId, regId, userId, 555111, 350_000m, "VND", "Paid", "PayOS", "gw-2", DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);
        var eventQuery = new FakeEventFinanceQuery([ev], [], regInfo);
        var capacity = new FakeCapacityPort(restoreResult: false);
        var refunds = new InMemoryRefundRepo();
        var uow = new StubFinanceUow();
        var user = new StubUser(managerId, isAdmin: false, isManager: true);

        var handler = new ResolveLatePaymentCommandHandler(
            paymentPort, eventQuery, capacity, refunds, uow, user);

        var res = await handler.Handle(new ResolveLatePaymentCommand(paymentId, "auto", RequireAdmin: false), default);

        Assert.Equal("refund_requested", res.Resolution);
        Assert.Single(refunds.Items);
        Assert.Equal(350_000m, refunds.Items[0].RefundAmount);
    }

    [Fact]
    public async Task AdminSettlements_RejectsManager_WhenRequireAdmin_And_NeutralizesCsvFormulas()
    {
        var ev = new EventFinanceInfo(
            Guid.NewGuid(), "=CMD|calc", Guid.NewGuid(), "Completed",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)), new TimeOnly(6, 0),
            "+Formula", "999", "ACB", null, null);
        var ledger = EventLedger.Create(ev.EventId, ev.OrganizerUserId, ev.Name, "VND");
        ledger.CreditTicketSale(1_000_000m);

        var eventQuery = new FakeEventFinanceQuery([ev], []);
        var paymentPort = new FakePaymentFinancePort([]);
        var ledgers = new InMemoryLedgerRepo([ledger]);
        var payouts = new InMemoryPayoutRepo();
        var refunds = new InMemoryRefundRepo();
        var settings = new InMemorySettingsRepo();

        var managerUser = new StubUser(Guid.NewGuid(), isAdmin: false, isManager: true);
        var exportHandler = new ExportSettlementsCsvQueryHandler(
            eventQuery, paymentPort, ledgers, payouts, refunds, settings, managerUser);

        await Assert.ThrowsAsync<DomainException>(() =>
            exportHandler.Handle(new ExportSettlementsCsvQuery(RequireAdmin: true), default));

        var adminUser = new StubUser(Guid.NewGuid(), isAdmin: true, isManager: false);
        var adminExport = new ExportSettlementsCsvQueryHandler(
            eventQuery, paymentPort, ledgers, payouts, refunds, settings, adminUser);
        var csvBytes = await adminExport.Handle(new ExportSettlementsCsvQuery(RequireAdmin: true), default);
        var csv = System.Text.Encoding.UTF8.GetString(csvBytes);

        Assert.Contains("\"'=CMD|calc\"", csv);
        Assert.Contains("\"'+Formula\"", csv);
    }

    private sealed class StubFinanceUow : IFinanceUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
    }

    private sealed class StubUser(Guid userId, bool isAdmin, bool isManager) : ICurrentUserAccessor
    {
        public Guid? UserId => userId;
        public bool IsInRole(string role)
            => (isAdmin && string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
               || (isManager && string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class InMemoryRefundRepo : IRefundRequestRepository
    {
        public List<RefundRequest> Items { get; } = [];
        public Task<RefundRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
        public Task<bool> HasOpenForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Items.Any(x => x.PaymentId == paymentId && x.Status != RefundRequestStatus.Rejected));
        public Task<IReadOnlyList<RefundRequest>> ListByUserAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RefundRequest>>(Items.Where(x => x.UserId == userId).ToList());
        public Task<IReadOnlyList<RefundRequest>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RefundRequest>>(Items.Where(x => x.EventId == eventId).ToList());
        public Task<IReadOnlyList<RefundRequest>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RefundRequest>>(Items.ToList());
        public Task<IReadOnlyList<RefundRequest>> ListSystemErrorClaimsAsync(bool pendingOnly, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RefundRequest>>(Items.Where(x => x.IsSystemErrorClaim && (!pendingOnly || x.Status == RefundRequestStatus.Requested)).ToList());
        public Task AddAsync(RefundRequest request, CancellationToken cancellationToken = default) { Items.Add(request); return Task.CompletedTask; }
        public void Update(RefundRequest request) { }
    }

    private sealed class InMemoryLedgerRepo(IEnumerable<EventLedger>? seed = null) : IEventLedgerRepository
    {
        private readonly List<EventLedger> _items = seed?.ToList() ?? [];
        public Task<EventLedger?> GetByEventIdAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.FirstOrDefault(x => x.EventId == eventId));
        public Task<IReadOnlyList<EventLedger>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EventLedger>>(_items.Where(x => x.OrganizerUserId == organizerUserId).ToList());
        public Task<IReadOnlyList<EventLedger>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EventLedger>>(_items.ToList());
        public Task AddAsync(EventLedger ledger, CancellationToken cancellationToken = default) { _items.Add(ledger); return Task.CompletedTask; }
        public void Update(EventLedger ledger) { }
    }

    private sealed class InMemoryPayoutRepo : IPayoutRequestRepository
    {
        public Task<PayoutRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<PayoutRequest?>(null);
        public Task<IReadOnlyList<PayoutRequest>> ListByOrganizerAsync(Guid organizerUserId, Guid? eventId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PayoutRequest>>([]);
        public Task<IReadOnlyList<PayoutRequest>> ListPendingAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PayoutRequest>>([]);
        public Task<IReadOnlyList<PayoutRequest>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PayoutRequest>>([]);
        public Task AddAsync(PayoutRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Update(PayoutRequest request) { }
    }

    private sealed class InMemorySettingsRepo : IPlatformFinanceSettingsRepository
    {
        private readonly PlatformFinanceSettings _s = PlatformFinanceSettings.CreateDefault();
        public Task<PlatformFinanceSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(_s);
        public void Update(PlatformFinanceSettings settings) { }
    }

    private sealed class FakeCapacityPort(bool restoreResult) : IRegistrationCapacityPort
    {
        public Task ReleaseSlotAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MarkRegistrationCancelledAfterRefundAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TryRestoreLateRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult(restoreResult);
    }

    private sealed class FakeEventFinanceQuery(
        IReadOnlyList<EventFinanceInfo> events,
        IReadOnlyList<EventRegistrationReconcileInfo> regs,
        RegistrationFinanceInfo? singleReg = null) : IEventFinanceQuery
    {
        public Task<EventFinanceInfo?> GetEventAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult(events.FirstOrDefault(x => x.EventId == eventId));
        public Task<IReadOnlyList<EventFinanceInfo>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EventFinanceInfo>>(events.Where(x => x.OrganizerUserId == organizerUserId).ToList());
        public Task<IReadOnlyList<EventFinanceInfo>> ListAllEventsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(events);
        public Task<RegistrationFinanceInfo?> GetRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult(singleReg);
        public Task<IReadOnlyList<Guid>> ListPaidEligibleRegistrationIdsAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>(regs.Select(r => r.RegistrationId).ToList());
        public Task<IReadOnlyList<EventRegistrationReconcileInfo>> ListEventRegistrationsForReconciliationAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult(regs);
    }

    private sealed class FakePaymentFinancePort(IReadOnlyList<PaymentReconcileInfo> orders) : IPaymentFinancePort
    {
        public Task<PaymentFinanceInfo?> GetByIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
        {
            var o = orders.FirstOrDefault(x => x.PaymentId == paymentId);
            return Task.FromResult(o is null ? null : new PaymentFinanceInfo(o.PaymentId, o.RegistrationId, o.UserId, o.Amount, o.Currency, o.Status, o.PaidAtUtc));
        }
        public Task<PaymentFinanceInfo?> GetPaidByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentFinanceInfo?>(null);
        public Task<PaymentFinanceInfo?> GetSettledByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentFinanceInfo?>(null);
        public Task MarkRefundedAsync(Guid paymentId, decimal refundAmount, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<PaymentReconcileInfo>> ListByRegistrationsAsync(IReadOnlyList<Guid> registrationIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PaymentReconcileInfo>>(orders.Where(o => registrationIds.Contains(o.RegistrationId)).ToList());
        public Task<PaymentGatewaySyncSummary> SyncPendingOrExpiredWithGatewayAsync(IReadOnlyList<Guid>? registrationIds, DateTime lookbackFromUtc, int maxOrdersToCheck, CancellationToken cancellationToken = default)
            => Task.FromResult(new PaymentGatewaySyncSummary(true, 0, 0, 0, []));
    }
}
