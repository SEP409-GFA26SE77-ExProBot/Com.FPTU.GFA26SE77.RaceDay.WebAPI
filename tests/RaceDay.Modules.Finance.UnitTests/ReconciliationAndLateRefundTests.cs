using Microsoft.Extensions.Logging.Abstractions;
using MediatR;
using RaceDay.Modules.Finance.Application.Wallet;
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

public sealed partial class ReconciliationAndLateRefundTests
{
    [Fact]
    public async Task PayoutConfirmationRetryDoesNotDebitTwice()
    {
        var owner = Guid.NewGuid(); var eventId = Guid.NewGuid();
        var payout = PayoutRequest.Create(eventId, owner, "Race", 570000, null, "MB", "0012345678", "A", null, null, "970422");
        payout.Approve();
        var ledger = EventLedger.Create(eventId, owner, "Race", "VND");
        ledger.CreditTicketSale(2000000); ledger.ReservePayout(570000);
        var handler = new RaceDay.Modules.Finance.Application.Admin.ConfirmTransferAdminPayoutCommandHandler(
            new InMemoryPayoutRepo(payout), new InMemoryLedgerRepo([ledger]), new FakeEventFinanceQuery([], []),
            new StubFinanceUow(), new StubUser(Guid.NewGuid(), false, true));
        var command = new RaceDay.Modules.Finance.Application.Admin.ConfirmTransferAdminPayoutCommand(payout.Id, "https://example.invalid/receipt");
        await handler.Handle(command, default);
        await handler.Handle(command, default);
        Assert.Equal(570000, ledger.WithdrawnTotal);
        Assert.Equal(0, ledger.PayoutPending);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command with { ReceiptUrl="https://example.invalid/other" }, default));
    }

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
    public async Task EventCancelledRefundHandler_Creates_Full_Refund_Per_Paid_Ticket_For_Manager()
    {
        var refunds = new InMemoryRefundRepo();
        var eventId = Guid.NewGuid();
        var paidReg = Guid.NewGuid();
        var freeReg = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var payments = new FakePaymentFinancePort(
        [
            new PaymentReconcileInfo(paymentId, paidReg, Guid.NewGuid(), 1, 500_000m, "VND", "Paid", "PayOS", "gw-1", DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);
        var handler = new EventCancelledRefundHandler(
            refunds, payments, new StubFinanceUow(), NullLogger<EventCancelledRefundHandler>.Instance);
        var evt = new RaceEventCancelledIntegrationEvent(
            eventId, "Giải test", Guid.NewGuid(), "Không được cấp phép", [paidReg, freeReg]);

        await handler.Handle(new IntegrationEventOccurred(evt), default);
        await handler.Handle(new IntegrationEventOccurred(evt), default);

        var created = Assert.Single(refunds.Items);
        Assert.Equal(paymentId, created.PaymentId);
        Assert.Equal(eventId, created.EventId);
        Assert.Equal(500_000m, created.RefundAmount);
        Assert.Equal(100m, created.RefundPercent);
        Assert.Equal(RefundRequestStatus.Requested, created.Status);
        Assert.False(created.HasBankAccount);
        Assert.StartsWith(EventCancelledRefundHandler.ReasonPrefix, created.Reason);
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

    [Fact]
    public async Task ManualRefund_ApprovalDoesNotRecordPayment_ConfirmationDoes_AndRetriesAreIdempotent()
    {
        var refund = RefundRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            500_000m, 500_000m, 100, "Lỗi hệ thống khi thanh toán", isSystemErrorClaim: true);
        refund.SetBankAccount("VCB", "001234", "NGUYEN VAN A");
        var refunds = new InMemoryRefundRepo();
        refunds.Items.Add(refund);
        var ledger = EventLedger.Create(refund.EventId, Guid.NewGuid(), "Race", "VND");
        ledger.CreditTicketSale(1_000_000);
        var ledgers = new InMemoryLedgerRepo([ledger]);
        var payments = new FakePaymentFinancePort([
            new PaymentReconcileInfo(refund.PaymentId, refund.RegistrationId, refund.UserId, 123, 500_000,
                "VND", "Paid", "PayOS", "tx", DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);
        var capacity = new FakeCapacityPort(false);
        var registration = new RegistrationFinanceInfo(refund.RegistrationId, refund.EventId, Guid.NewGuid(), refund.UserId,
            "confirmed", "Race", ledger.OrganizerUserId, "RegistrationOpen", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            null, "A", "a@example.com", "001");
        var events = new FakeEventFinanceQuery([], [], registration);
        var uow = new StubFinanceUow();
        var manager = new StubUser(Guid.NewGuid(), false, true);
        var approve = new ApproveSystemErrorRefundCommandHandler(refunds, ledgers, payments, capacity, events, uow, manager);
        var result = await approve.Handle(new(refund.Id), default);
        await approve.Handle(new(refund.Id), default);
        Assert.Equal("approved", result.Status);
        Assert.Equal(500_000, ledger.RefundPending);
        Assert.Equal(0, ledger.RefundedTotal);
        Assert.Equal(0, payments.ManualRefundCalls);
        Assert.Contains(refund.RegistrationId, capacity.Cancelled);
        var pending = await new ListSystemErrorRefundsQueryHandler(refunds, events, manager).Handle(new(true), default);
        Assert.Single(pending);

        var publisher = new FakePublisher();
        var confirm = new ConfirmRefundTransferCommandHandler(refunds, ledgers, payments, capacity, events, uow, publisher, manager);
        await confirm.Handle(new(refund.Id, "https://example.com/receipt.pdf"), default);
        await confirm.Handle(new(refund.Id, "https://example.com/receipt.pdf"), default);
        Assert.Equal(RefundRequestStatus.Refunded, refund.Status);
        Assert.Equal(0, ledger.RefundPending);
        Assert.Equal(500_000, ledger.RefundedTotal);
        Assert.Equal(1, payments.ManualRefundCalls);
        Assert.Single(publisher.Events);
        await Assert.ThrowsAsync<DomainException>(() => confirm.Handle(new(refund.Id, "https://example.com/other.pdf"), default));
    }

    [Fact]
    public async Task AutoRefund_RequiresOwnerBankDetails_AndRunnerCannotApprove()
    {
        var refund = RefundRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            500_000, 425_000, 85, "BTC từ chối hồ sơ", autoFromOrganizerReject: true);
        var refunds = new InMemoryRefundRepo();
        refunds.Items.Add(refund);
        var uow = new StubFinanceUow();
        var verification = BankVerificationTests.CreateService();
        var verified = await verification.VerifyAsync(refund.UserId, new("970422", "001234"), default);
        var bank = new BankAccountDto("forged", "001234", "forged", Bin: "970422", VerificationToken: verified.VerificationToken);
        var stranger = new SaveRefundBankAccountCommandHandler(refunds, uow, new StubUser(Guid.NewGuid(), false, false), verification);
        await Assert.ThrowsAsync<DomainException>(() => stranger.Handle(new(refund.Id, bank), default));
        var owner = new StubUser(refund.UserId, false, false);
        var save = new SaveRefundBankAccountCommandHandler(refunds, uow, owner, verification);
        await Assert.ThrowsAsync<DomainException>(() => save.Handle(new(refund.Id, bank with { VerificationToken = null }), default));
        await Assert.ThrowsAsync<DomainException>(() => save.Handle(new(refund.Id, bank with { AccountNumber = "991234" }), default));
        Assert.False(refund.HasBankAccount);
        var result = await save.Handle(new(refund.Id, bank), default);
        Assert.Equal("001234", result.BankAccount!.AccountNumber);
        Assert.Equal("NGUYEN VAN A", result.BankAccount.AccountHolderName);
        Assert.Equal("970422", result.BankAccount.Bin);
        var events = new FakeEventFinanceQuery([], []);
        var list = await new ListSystemErrorRefundsQueryHandler(refunds, events, new StubUser(Guid.NewGuid(), false, true))
            .Handle(new(true), default);
        Assert.Equal("organizer_rejected", Assert.Single(list).ClaimCategory);
        var approve = new ApproveSystemErrorRefundCommandHandler(refunds, new InMemoryLedgerRepo(),
            new FakePaymentFinancePort([]), new FakeCapacityPort(false), events, uow, owner);
        await Assert.ThrowsAsync<DomainException>(() => approve.Handle(new(refund.Id), default));
    }

    [Fact]
    public async Task CreateRefund_RequiresBank_AndDoesNotCancelOrPay()
    {
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var regId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var ev = new EventFinanceInfo(eventId, "Race", Guid.NewGuid(), "RegistrationOpen",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), null, null, null, null, null, null);
        var reg = new RegistrationFinanceInfo(regId, eventId, Guid.NewGuid(), userId, "confirmed", "Race",
            ev.OrganizerUserId, "RegistrationOpen", ev.EventDate, null, "A", "a@example.com", "001");
        var payments = new FakePaymentFinancePort([
            new PaymentReconcileInfo(paymentId, regId, userId, 123, 500_000, "VND", "Paid", "PayOS", "tx",
                DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);
        var refunds = new InMemoryRefundRepo();
        var verification = BankVerificationTests.CreateService();
        var verified = await verification.VerifyAsync(userId, new("970422", "001234"), default);
        var handler = new CreateRefundCommandHandler(refunds, payments, new FakeEventFinanceQuery([ev], [], reg),
            new StubFinanceUow(), new StubUser(userId, false, false), verification);
        var body = new CreateRefundRequestDto(paymentId, "Thanh toán bị lỗi hệ thống", SystemErrorClaim: true);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(body), default));
        Assert.Empty(refunds.Items);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(body with {
            BankAccount = new("MB", "001234", "A", Bin: "970422") }), default));
        Assert.Empty(refunds.Items);
        var result = await handler.Handle(new(body with { BankAccount = new("forged", "001234", "forged",
            Bin: "970422", VerificationToken: verified.VerificationToken) }), default);
        Assert.Equal("requested", result.Status);
        Assert.Equal("001234", result.BankAccount!.AccountNumber);
        Assert.Equal("NGUYEN VAN A", result.BankAccount.AccountHolderName);
        Assert.Equal("970422", result.BankAccount.Bin);
        Assert.Equal(0, payments.ManualRefundCalls);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(body), default));
    }

    [Theory]
    [InlineData(100, 500_000)]
    [InlineData(75, 425_000)]
    [InlineData(10, 0)]
    public async Task OrganizerReject_QueuesManualRefundAtExistingPolicy_AndCancelsWithoutPaying(int daysUntil, decimal expectedRefund)
    {
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var regId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var ev = new EventFinanceInfo(eventId, "Race", Guid.NewGuid(), "RegistrationOpen",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(daysUntil)), null, null, null, null, null, null);
        var payments = new FakePaymentFinancePort([
            new PaymentReconcileInfo(paymentId, regId, userId, 123, 500_000, "VND", "Paid", "PayOS", "tx",
                DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, false)
        ]);
        var refunds = new InMemoryRefundRepo();
        var capacity = new FakeCapacityPort(false);
        var handler = new RegistrationRejectedRefundHandler(refunds, new InMemorySettingsRepo(), payments,
            new FakeEventFinanceQuery([ev], []), capacity, new StubFinanceUow(), NullLogger<RegistrationRejectedRefundHandler>.Instance);
        var notification = new IntegrationEventOccurred(new RegistrationRejectedIntegrationEvent(regId, eventId, userId, "Thiếu hồ sơ"));
        await handler.Handle(notification, default);
        await handler.Handle(notification, default);
        Assert.Equal(0, payments.ManualRefundCalls);
        Assert.Contains(regId, capacity.Cancelled);
        if (expectedRefund == 0) Assert.Empty(refunds.Items);
        else
        {
            var refund = Assert.Single(refunds.Items);
            Assert.Equal(expectedRefund, refund.RefundAmount);
            Assert.True(refund.AutoFromOrganizerReject);
            Assert.False(refund.HasBankAccount);
            Assert.Equal(RefundRequestStatus.Requested, refund.Status);
        }
    }

    private sealed class FakePublisher : IPublisher
    {
        public List<object> Events { get; } = [];
        public Task Publish(object notification, CancellationToken cancellationToken = default)
        { Events.Add(notification); return Task.CompletedTask; }
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification
        { Events.Add(notification); return Task.CompletedTask; }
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
            => Task.FromResult<IReadOnlyList<RefundRequest>>(Items.Where(x => !pendingOnly || x.Status is RefundRequestStatus.Requested or RefundRequestStatus.Approved).ToList());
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

    private sealed class InMemoryPayoutRepo(PayoutRequest? payout = null) : IPayoutRequestRepository
    {
        public Task<PayoutRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(payout?.Id == id ? payout : null);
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
        public HashSet<Guid> Cancelled { get; } = [];
        public Task CancelForRefundAsync(Guid registrationId, CancellationToken cancellationToken = default)
        { Cancelled.Add(registrationId); return Task.CompletedTask; }
        public Task MarkRegistrationCancelledAfterRefundAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TryRestoreLateRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult(restoreResult);
    }

    private sealed class FakeEventFinanceQuery(
        IReadOnlyList<EventFinanceInfo> events,
        IReadOnlyList<EventRegistrationReconcileInfo> regs,
        RegistrationFinanceInfo? singleReg = null,
        IReadOnlyList<RegistrationFinanceInfo>? groupRegs = null) : IEventFinanceQuery
    {
        public Task<EventFinanceInfo?> GetEventAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult(events.FirstOrDefault(x => x.EventId == eventId));
        public Task<IReadOnlyList<EventFinanceInfo>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EventFinanceInfo>>(events.Where(x => x.OrganizerUserId == organizerUserId).ToList());
        public Task<IReadOnlyList<EventFinanceInfo>> ListAllEventsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(events);
        public Task<RegistrationFinanceInfo?> GetRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult(groupRegs?.FirstOrDefault(x => x.RegistrationId == registrationId) ?? singleReg);
        public Task<IReadOnlyList<Guid>> ListPaidEligibleRegistrationIdsAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>(regs.Select(r => r.RegistrationId).ToList());
        public Task<IReadOnlyList<EventRegistrationReconcileInfo>> ListEventRegistrationsForReconciliationAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult(regs);
    }

    private sealed class FakePaymentFinancePort(
        IReadOnlyList<PaymentReconcileInfo> orders,
        IReadOnlyList<PaymentFinanceInfo>? groupPayments = null) : IPaymentFinancePort
    {
        public Task<PaymentFinanceInfo?> GetByIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
        {
            if (groupPayments?.FirstOrDefault(x => x.PaymentId == paymentId) is { } groupPayment)
                return Task.FromResult<PaymentFinanceInfo?>(groupPayment);
            var o = orders.FirstOrDefault(x => x.PaymentId == paymentId);
            return Task.FromResult(o is null ? null : new PaymentFinanceInfo(o.PaymentId, o.RegistrationId, o.UserId, o.Amount, o.Currency, o.Status, o.PaidAtUtc));
        }
        public Task<PaymentFinanceInfo?> GetPaidByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default)
            => GetByIdAsync(groupPayments?.FirstOrDefault(x => x.GroupItems is null && x.RegistrationId == registrationId && x.Status == "Paid")?.PaymentId
                ?? orders.FirstOrDefault(x => x.RegistrationId == registrationId && x.Status == "Paid")?.PaymentId ?? Guid.Empty, cancellationToken);
        public Task<PaymentFinanceInfo?> GetSettledByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentFinanceInfo?>(null);
        public int ManualRefundCalls { get; private set; }
        public Task RecordManualRefundAsync(Guid paymentId, Guid refundId, decimal refundAmount, string receiptUrl, CancellationToken cancellationToken = default)
        { ManualRefundCalls++; return Task.CompletedTask; }
        public Task<IReadOnlyList<PaymentReconcileInfo>> ListByRegistrationsAsync(IReadOnlyList<Guid> registrationIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PaymentReconcileInfo>>(orders.Where(o => registrationIds.Contains(o.RegistrationId)).ToList());
        public Task<PaymentGatewaySyncSummary> SyncPendingOrExpiredWithGatewayAsync(IReadOnlyList<Guid>? registrationIds, DateTime lookbackFromUtc, int maxOrdersToCheck, CancellationToken cancellationToken = default)
            => Task.FromResult(new PaymentGatewaySyncSummary(true, 0, 0, 0, []));
    }
}
