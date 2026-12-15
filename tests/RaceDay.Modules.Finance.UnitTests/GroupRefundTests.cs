using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Refunds;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Domain.Ledger;
using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.UnitTests;

public sealed partial class ReconciliationAndLateRefundTests
{
    [Fact]
    public async Task GroupRefund_OneRequestToPayer_CancelsAllTickets_AndTransfersOnce()
    {
        var g = new GroupRefundContext();
        var request = await g.CreateAsync();
        Assert.Single(g.Refunds.Items);
        Assert.Equal(g.PayerId, request.UserId);
        Assert.Equal(g.Payment.Amount, request.Amount);
        Assert.Equal("requested", request.Status);
        Assert.Empty(g.Capacity.Cancelled);
        Assert.Equal(0, g.Payments.ManualRefundCalls);
        Assert.Contains("Hoàn cả nhóm 2 VĐV", request.Reason);

        var approve = new ApproveSystemErrorRefundCommandHandler(g.Refunds, g.Ledgers, g.Payments,
            g.Capacity, g.Events, new StubFinanceUow(), new StubUser(Guid.NewGuid(), false, true));
        await approve.Handle(new(request.Id), default);
        await approve.Handle(new(request.Id), default);
        Assert.Equal("approved", (await new ListMyRefundsQueryHandler(g.Refunds,
            new StubUser(g.PayerId, false, false)).Handle(new(), default)).Single().Status);
        Assert.True(g.Capacity.Cancelled.SetEquals(g.Registrations.Select(x => x.RegistrationId)));
        Assert.Equal(g.Payment.Amount, g.Ledger.RefundPending);
        Assert.Equal(0, g.Payments.ManualRefundCalls);

        var transfer = new ConfirmRefundTransferCommandHandler(g.Refunds, g.Ledgers, g.Payments,
            g.Capacity, g.Events, new StubFinanceUow(), new FakePublisher(), new StubUser(Guid.NewGuid(), false, true));
        var command = new ConfirmRefundTransferCommand(request.Id, "https://example.test/group-refund.pdf");
        var result = await transfer.Handle(command, default);
        await transfer.Handle(command, default);
        Assert.Equal("refunded", result.Status);
        Assert.Equal(g.PayerId, result.UserId);
        Assert.Equal(1, g.Payments.ManualRefundCalls);
        Assert.Equal(g.Payment.Amount, g.Ledger.RefundedTotal);
        Assert.Equal(0, g.Ledger.RefundPending);
    }

    [Fact]
    public async Task GroupRefund_OnlyPayerCanRequest_AndCannotSubmitTwice()
    {
        var g = new GroupRefundContext();
        await Assert.ThrowsAsync<DomainException>(() => g.CreateAsync(Guid.NewGuid()));
        Assert.Empty(g.Refunds.Items);
        await g.CreateAsync();
        await Assert.ThrowsAsync<DomainException>(() => g.CreateAsync());
        Assert.Single(g.Refunds.Items);
    }

    [Fact]
    public async Task GroupRefund_ExistingMemberClaimPreventsWholeGroupClaim()
    {
        var g = new GroupRefundContext();
        var member = g.Payment.GroupItems![1];
        g.Refunds.Items.Add(RefundRequest.Create(member.PaymentId, member.RegistrationId,
            g.Event.EventId, g.PayerId, member.Amount, member.Amount, 100, "Lỗi thanh toán thành viên", isSystemErrorClaim: true));
        await Assert.ThrowsAsync<DomainException>(() => g.CreateAsync());
        Assert.Single(g.Refunds.Items);
    }

    [Theory]
    [InlineData("Refunded")]
    [InlineData("Pending")]
    public async Task GroupRefund_RequiresEveryMemberPaymentToBePaid(string memberStatus)
    {
        var g = new GroupRefundContext(memberStatus);
        await Assert.ThrowsAsync<DomainException>(() => g.CreateAsync());
        Assert.Empty(g.Refunds.Items);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("finished")]
    public async Task GroupRefund_ApprovalChecksEveryTicketBeforeCancelling(string memberStatus)
    {
        var g = new GroupRefundContext();
        var request = await g.CreateAsync();
        g.Registrations[1] = g.Registrations[1] with { Status = memberStatus };
        var approve = new ApproveSystemErrorRefundCommandHandler(g.Refunds, g.Ledgers, g.Payments,
            g.Capacity, g.Events, new StubFinanceUow(), new StubUser(Guid.NewGuid(), false, true));
        await Assert.ThrowsAsync<DomainException>(() => approve.Handle(new(request.Id), default));
        Assert.Empty(g.Capacity.Cancelled);
        Assert.Equal(0, g.Ledger.RefundPending);
    }

    [Fact]
    public async Task GroupRefund_EventCancellationDoesNotCreateAdditionalMemberClaims()
    {
        var g = new GroupRefundContext();
        await g.CreateAsync();
        var handler = new EventCancelledRefundHandler(g.Refunds, g.Payments, new StubFinanceUow(),
            NullLogger<EventCancelledRefundHandler>.Instance);
        await handler.Handle(new IntegrationEventOccurred(new RaceEventCancelledIntegrationEvent(
            g.Event.EventId, g.Event.Name, g.Event.OrganizerUserId, "Hủy giải",
            g.Registrations.Select(x => x.RegistrationId).ToList())), default);
        Assert.Single(g.Refunds.Items);
    }

    private sealed class GroupRefundContext
    {
        public Guid PayerId { get; } = Guid.NewGuid();
        public EventFinanceInfo Event { get; }
        public RegistrationFinanceInfo[] Registrations { get; }
        public PaymentFinanceInfo Payment { get; }
        public FakePaymentFinancePort Payments { get; }
        public FakeEventFinanceQuery Events { get; }
        public InMemoryRefundRepo Refunds { get; } = new();
        public FakeCapacityPort Capacity { get; } = new(false);
        public EventLedger Ledger { get; }
        public InMemoryLedgerRepo Ledgers { get; }

        public GroupRefundContext(string memberPaymentStatus = "Paid")
        {
            Event = new(Guid.NewGuid(), "Race", Guid.NewGuid(), "RegistrationOpen",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), null, null, null, null, null, null);
            // Participants may be different accounts; the payer owns the whole refund.
            Registrations = Enumerable.Range(0, 2).Select(i => new RegistrationFinanceInfo(
                Guid.NewGuid(), Event.EventId, Guid.NewGuid(), Guid.NewGuid(), "confirmed", Event.Name,
                Event.OrganizerUserId, Event.Status, Event.EventDate, null, $"Runner {i}")).ToArray();
            var parentId = Guid.NewGuid();
            var items = Registrations.Select((r, i) => new PaymentFinanceInfo(Guid.NewGuid(), r.RegistrationId,
                PayerId, (i + 1) * 100_000, "VND", i == 0 ? "Paid" : memberPaymentStatus, DateTime.UtcNow, parentId)).ToArray();
            Payment = new(parentId, Registrations[0].RegistrationId, PayerId, 300_000, "VND", "Paid",
                DateTime.UtcNow, GroupItems: items);
            Payments = new([], [Payment, .. items]);
            Events = new([Event], [], groupRegs: Registrations);
            Ledger = EventLedger.Create(Event.EventId, Event.OrganizerUserId, Event.Name, "VND");
            Ledger.CreditTicketSale(Payment.Amount);
            Ledgers = new([Ledger]);
        }

        public async Task<RefundRequestDto> CreateAsync(Guid? callerId = null)
        {
            var verification = BankVerificationTests.CreateService();
            var userId = callerId ?? PayerId;
            var bank = await verification.VerifyAsync(userId, new("970422", "001234"), default);
            var handler = new CreateRefundCommandHandler(Refunds, Payments, Events, new StubFinanceUow(),
                new StubUser(userId, false, false), verification);
            return await handler.Handle(new(new(Payment.PaymentId, "Thanh toán cả nhóm bị lỗi hệ thống",
                SystemErrorClaim: true, BankAccount: new("MB", "001234", "NGUYEN VAN A",
                    Bin: "970422", VerificationToken: bank.VerificationToken))), default);
        }
    }
}
