using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Finance;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Payment.IntegrationTests;

public sealed partial class GroupCheckoutIdempotencyTests
{
    [Fact]
    public async Task Whole_group_refund_records_parent_and_members_once_for_the_payer()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var parent = await CheckoutAsync(group, payOs);
        await ConfirmPaidAsync(parent.Id, new ConcurrentBag<object>());
        var refundId = Guid.NewGuid();
        const string receipt = "https://example.test/group-transfer.pdf";

        await using (var db = pg.CreateDbContext())
        {
            var port = new PaymentFinancePort(db, payOs,
                new ConfirmOnlyMediator(pg, new ConcurrentBag<object>()), new EmptyConfig(),
                NullLogger<PaymentFinancePort>.Instance);
            var info = await port.GetByIdAsync(parent.Id);
            Assert.NotNull(info);
            Assert.Equal(OwnerId, info.UserId);
            Assert.Equal(2, info.GroupItems!.Count);
            Assert.All(info.GroupItems, item =>
            {
                Assert.Equal(OwnerId, item.UserId);
                Assert.Equal(parent.Id, item.ParentPaymentId);
                Assert.Contains(item.RegistrationId, group.RegistrationIds);
            });
            Assert.Equal(info.Amount, info.GroupItems.Sum(x => x.Amount));
            await port.RecordManualRefundAsync(parent.Id, refundId, info.Amount, receipt);
            await port.RecordManualRefundAsync(parent.Id, refundId, info.Amount, receipt);
            await Assert.ThrowsAsync<DomainException>(() => port.RecordManualRefundAsync(
                parent.Id, Guid.NewGuid(), info.Amount, receipt));
        }

        await using var check = pg.CreateDbContext();
        var orders = await check.PaymentOrders.Include(x => x.Transactions)
            .Where(x => x.Id == parent.Id || x.ParentPaymentId == parent.Id).ToListAsync();
        Assert.Equal(3, orders.Count);
        Assert.All(orders, order =>
        {
            Assert.Equal(PaymentStatus.Refunded, order.Status);
            var tx = Assert.Single(order.Transactions, x => x.TransactionType == "refund");
            Assert.Equal(order.Amount, tx.Amount);
            Assert.Equal($"manual-refund-{refundId:N}", tx.GatewayTransactionId);
        });
        Assert.Equal(1, payOs.CreateCount);
    }
}
