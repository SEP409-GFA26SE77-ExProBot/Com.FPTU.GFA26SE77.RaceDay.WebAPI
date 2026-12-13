using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Payment.Application;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Finance;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Payment.IntegrationTests;

/// <summary>
/// Review lần 2: đối soát PayOS phải thấy đơn cha nhóm, và đơn con đi theo trạng thái đơn cha khi hết hạn.
/// </summary>
public sealed partial class GroupCheckoutIdempotencyTests
{
    [Fact]
    public async Task Reconcile_by_member_registration_finds_group_parent_and_confirms_late_payment()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var parent = await CheckoutAsync(group, payOs);

        payOs.LinkStatus = "PAID"; // webhook bị lỡ, chỉ đối soát mới thấy
        var published = new ConcurrentBag<object>();
        var summary = await ReconcileAsync(payOs, group.RegistrationIds, published);

        Assert.Equal(1, summary.CheckedCount);
        Assert.Single(summary.RecoveredOrderCodes);
        await using var db = pg.CreateDbContext();
        Assert.Equal(PaymentStatus.Paid, (await db.PaymentOrders.SingleAsync(x => x.Id == parent.Id)).Status);
        Assert.All(
            await db.PaymentOrders.Where(x => x.ParentPaymentId == parent.Id).ToListAsync(),
            c => Assert.Equal(PaymentStatus.Paid, c.Status));
        Assert.Equal(2, published.OfType<IntegrationEventOccurred>()
            .Count(e => e.Event is PaymentCompletedIntegrationEvent));
    }

    [Fact]
    public async Task Reconcile_expiring_group_parent_expires_children_too()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var parent = await CheckoutAsync(group, payOs);

        payOs.LinkStatus = "EXPIRED";
        var summary = await ReconcileAsync(payOs, group.RegistrationIds, new ConcurrentBag<object>());

        Assert.Equal(1, summary.MarkedExpiredCount);
        await using var db = pg.CreateDbContext();
        Assert.Equal(PaymentStatus.Expired, (await db.PaymentOrders.SingleAsync(x => x.Id == parent.Id)).Status);
        Assert.All(
            await db.PaymentOrders.Where(x => x.ParentPaymentId == parent.Id).ToListAsync(),
            c => Assert.Equal(PaymentStatus.Expired, c.Status));
    }

    [Fact]
    public async Task Sync_expiring_group_parent_expires_children_too()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var parent = await CheckoutAsync(group, payOs);

        payOs.LinkStatus = "CANCELLED";
        await using (var db = pg.CreateDbContext())
        {
            var handler = new SyncPaymentFromPayOsCommandHandler(
                new PaymentRepository(db),
                payOs,
                new ConfirmOnlyMediator(pg, new ConcurrentBag<object>()),
                new StubUser(OwnerId),
                new PaymentUnitOfWork(db),
                new EmptyConfig());
            var dto = await handler.Handle(new SyncPaymentFromPayOsCommand(parent.Id), CancellationToken.None);
            Assert.Equal(PaymentStatus.Expired.ToString(), dto.Status, ignoreCase: true);
        }

        await using var check = pg.CreateDbContext();
        Assert.All(
            await check.PaymentOrders.Where(x => x.ParentPaymentId == parent.Id).ToListAsync(),
            c => Assert.Equal(PaymentStatus.Expired, c.Status));
    }

    private async Task<RaceDay.Modules.Payment.Contracts.Payments.PaymentGatewaySyncSummary> ReconcileAsync(
        FakePayOs payOs,
        IReadOnlyList<Guid> registrationIds,
        ConcurrentBag<object> published)
    {
        await using var db = pg.CreateDbContext();
        var port = new PaymentFinancePort(
            db,
            payOs,
            new ConfirmOnlyMediator(pg, published),
            new EmptyConfig(),
            NullLogger<PaymentFinancePort>.Instance);
        return await port.SyncPendingOrExpiredWithGatewayAsync(
            registrationIds, DateTime.UtcNow.AddDays(-1), 50, CancellationToken.None);
    }
}
