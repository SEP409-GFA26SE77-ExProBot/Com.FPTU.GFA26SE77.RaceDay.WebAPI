using System.Collections.Concurrent;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using RaceDay.Modules.Event.Contracts.Registrations;
using RaceDay.Modules.Payment.Application;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Payment.IntegrationTests;

/// <summary>
/// Checkout nhóm không được tạo link PayOS thứ hai cho cùng GroupId (review PR #100):
/// đơn cha đã Paid nhưng Event chưa cập nhật, 2 request đồng thời, link cũ còn trả được tiền.
/// Chạy trên Postgres thật với migration thật.
/// </summary>
public sealed partial class GroupCheckoutIdempotencyTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private static readonly Guid OwnerId = Guid.NewGuid();

    [Fact]
    public async Task Paid_parent_with_event_not_yet_updated_does_not_create_second_link()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");

        var first = await CheckoutAsync(group, payOs);

        // Webhook/sync ghi nhận PAID; Event chưa nhận PaymentCompleted nên vẫn báo pending_payment.
        var published = new ConcurrentBag<object>();
        await ConfirmPaidAsync(first.Id, published);
        Assert.Equal("pending_payment", group.GroupStatus);

        var ex = await Assert.ThrowsAsync<DomainException>(() => CheckoutAsync(group, payOs));
        Assert.Contains("đã được thanh toán", ex.Message);

        Assert.Equal(1, payOs.CreateCount);
        await using var db = pg.CreateDbContext();
        var parents = await ParentsAsync(db, group.GroupId);
        var parent = Assert.Single(parents);
        Assert.Equal(PaymentStatus.Paid, parent.Status);
        Assert.Equal(2, published.OfType<IntegrationEventOccurred>()
            .Count(e => e.Event is PaymentCompletedIntegrationEvent));
    }

    [Fact]
    public async Task Concurrent_checkouts_for_same_group_create_one_parent_and_one_link()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING", createDelay: TimeSpan.FromMilliseconds(400));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CheckoutAsync(group, payOs)));

        Assert.Equal(1, payOs.CreateCount);
        Assert.Single(results.Select(r => r.Id).Distinct());
        await using var db = pg.CreateDbContext();
        var parent = Assert.Single(await ParentsAsync(db, group.GroupId));
        Assert.Equal(PaymentStatus.Pending, parent.Status);
        Assert.Equal(2, await db.PaymentOrders.CountAsync(x => x.ParentPaymentId == parent.Id));
    }

    [Fact]
    public async Task Live_link_still_pending_after_local_ttl_is_reused_not_recreated()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var first = await CheckoutAsync(group, payOs);
        await AgePaymentAsync(first.Id, TimeSpan.FromHours(2));

        var second = await CheckoutAsync(group, payOs);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, payOs.CreateCount);
    }

    [Fact]
    public async Task Live_link_expired_at_payos_is_recreated_and_old_set_expired()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var first = await CheckoutAsync(group, payOs);

        payOs.LinkStatus = "EXPIRED";
        var second = await CheckoutAsync(group, payOs);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, payOs.CreateCount);
        await using var db = pg.CreateDbContext();
        var parents = await ParentsAsync(db, group.GroupId);
        Assert.Single(parents, p => p.Status == PaymentStatus.Pending);
        Assert.Equal(PaymentStatus.Expired, parents.Single(p => p.Id == first.Id).Status);
        Assert.All(
            await db.PaymentOrders.Where(x => x.ParentPaymentId == first.Id).ToListAsync(),
            c => Assert.Equal(PaymentStatus.Expired, c.Status));
    }

    [Fact]
    public async Task PayOs_reports_paid_for_pending_parent_confirms_and_refuses_new_link()
    {
        var group = NewGroup();
        var payOs = new FakePayOs(isMock: false, linkStatus: "PENDING");
        var first = await CheckoutAsync(group, payOs);

        payOs.LinkStatus = "PAID";
        var published = new ConcurrentBag<object>();
        await Assert.ThrowsAsync<DomainException>(() => CheckoutAsync(group, payOs, published));

        Assert.Equal(1, payOs.CreateCount);
        await using var db = pg.CreateDbContext();
        var parent = Assert.Single(await ParentsAsync(db, group.GroupId));
        Assert.Equal(first.Id, parent.Id);
        Assert.Equal(PaymentStatus.Paid, parent.Status);
        Assert.All(
            await db.PaymentOrders.Where(x => x.ParentPaymentId == parent.Id).ToListAsync(),
            c => Assert.Equal(PaymentStatus.Paid, c.Status));
        Assert.Equal(2, published.OfType<IntegrationEventOccurred>().Count());
    }

    [Fact]
    public async Task Database_rejects_second_pending_parent_for_same_group()
    {
        var groupId = Guid.NewGuid();
        await using var db = pg.CreateDbContext();
        db.PaymentOrders.Add(PaymentOrder.CreateForGroup(groupId, OwnerId, 100_000, "VND", NextOrderCode()));
        await db.SaveChangesAsync();

        await using var db2 = pg.CreateDbContext();
        db2.PaymentOrders.Add(PaymentOrder.CreateForGroup(groupId, OwnerId, 100_000, "VND", NextOrderCode()));
        await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
    }

    // ─── helpers ───────────────────────────────────────────

    private static long _orderSeed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 1_000_000_000L;

    private static long NextOrderCode() => Interlocked.Increment(ref _orderSeed) * 1000;

    private static GroupInfoStub NewGroup() => new(Guid.NewGuid());

    private async Task<PaymentDto> CheckoutAsync(
        GroupInfoStub group,
        FakePayOs payOs,
        ConcurrentBag<object>? published = null)
    {
        await using var db = pg.CreateDbContext();
        var handler = new CreateGroupCheckoutCommandHandler(
            group,
            new PaymentRepository(db),
            payOs,
            new StubUser(OwnerId),
            new PaymentUnitOfWork(db),
            new EmptyConfig(),
            new ConfirmOnlyMediator(pg, published ?? new ConcurrentBag<object>()));
        return await handler.Handle(
            new CreateGroupCheckoutCommand(group.GroupId, "https://example.test/return", "https://example.test/cancel"),
            CancellationToken.None);
    }

    private async Task ConfirmPaidAsync(Guid paymentId, ConcurrentBag<object> published)
    {
        await using var db = pg.CreateDbContext();
        var handler = new ConfirmPaymentPaidCommandHandler(
            new PaymentRepository(db), new PaymentUnitOfWork(db), new RecordingPublisher(published));
        await handler.Handle(new ConfirmPaymentPaidCommand(paymentId, null, "gw-tx-1", null), CancellationToken.None);
    }

    private async Task AgePaymentAsync(Guid paymentId, TimeSpan age)
    {
        await using var db = pg.CreateDbContext();
        var at = DateTime.UtcNow - age;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE payment.payments SET "CreatedAtUtc" = {at}, "UpdatedAtUtc" = {at} WHERE "Id" = {paymentId}""");
    }

    private static Task<List<PaymentOrder>> ParentsAsync(PaymentDbContext db, Guid groupId)
        => db.PaymentOrders.AsNoTracking()
            .Where(x => x.Purpose == PaymentPurpose.RegistrationGroup && x.ReferenceId == groupId)
            .ToListAsync();

    /// <summary>Module Event giả: nhóm 2 người, luôn pending_payment (mô phỏng Event chưa nhận PaymentCompleted).</summary>
    private sealed class GroupInfoStub(Guid groupId) : IRegistrationGroupCheckoutInfoQuery
    {
        private readonly Guid _eventId = Guid.NewGuid();
        private readonly Guid _distanceId = Guid.NewGuid();
        private readonly Guid[] _regs = [Guid.NewGuid(), Guid.NewGuid()];

        public Guid GroupId => groupId;
        public IReadOnlyList<Guid> RegistrationIds => _regs;
        public string GroupStatus => "pending_payment";

        public Task<RegistrationGroupCheckoutInfo?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var items = _regs.Select(r => new RegistrationCheckoutInfo(
                r, OwnerId, _eventId, _distanceId, "Giải test", "5KM", "5KM", 5, 450_000, "VND", "pending_payment", groupId))
                .ToList();
            return Task.FromResult<RegistrationGroupCheckoutInfo?>(
                new RegistrationGroupCheckoutInfo(groupId, OwnerId, _eventId, "Giải test", GroupStatus, "VND", items));
        }
    }

    private sealed class FakePayOs(bool isMock, string linkStatus, TimeSpan? createDelay = null) : IPayOsGateway
    {
        private int _createCount;

        public int CreateCount => _createCount;
        public string LinkStatus { get; set; } = linkStatus;
        public bool IsMock => isMock;

        public async Task<PayOsCreateResult> CreatePaymentLinkAsync(PayOsCreateRequest request, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _createCount);
            if (createDelay is { } d)
            {
                await Task.Delay(d, cancellationToken);
            }

            return new PayOsCreateResult($"https://pay.example.test/{request.OrderCode}", $"link-{request.OrderCode}", "{}");
        }

        public Task<PayOsPaymentLinkInfo?> GetPaymentLinkAsync(long orderCode, CancellationToken cancellationToken = default)
            => Task.FromResult<PayOsPaymentLinkInfo?>(new PayOsPaymentLinkInfo(orderCode, LinkStatus, $"link-{orderCode}", "{}"));

        public Task<PayOsRefundResult> RefundAsync(PayOsRefundRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public bool VerifyWebhookSignature(string rawBody, string? signatureHeader) => true;
    }

    /// <summary>Chỉ chuyển ConfirmPaymentPaidCommand sang handler thật (DbContext riêng, như request khác).</summary>
    private sealed class ConfirmOnlyMediator(PostgresFixture pg, ConcurrentBag<object> published) : IMediator
    {
        public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is not ConfirmPaymentPaidCommand cmd)
            {
                throw new NotSupportedException(request.GetType().Name);
            }

            await using var db = pg.CreateDbContext();
            var handler = new ConfirmPaymentPaidCommandHandler(
                new PaymentRepository(db), new PaymentUnitOfWork(db), new RecordingPublisher(published));
            return (TResponse)(object)await handler.Handle(cmd, cancellationToken);
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => throw new NotSupportedException();
    }

    private sealed class RecordingPublisher(ConcurrentBag<object> published) : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default)
        {
            published.Add(notification);
            return Task.CompletedTask;
        }

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification
        {
            published.Add(notification!);
            return Task.CompletedTask;
        }
    }

    private sealed class StubUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId => userId;
        public bool IsInRole(string role) => false;
    }

    private sealed class EmptyConfig : IConfiguration
    {
        public string? this[string key] { get => null; set { } }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IChangeToken GetReloadToken() => throw new NotSupportedException();
        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
    }
}
