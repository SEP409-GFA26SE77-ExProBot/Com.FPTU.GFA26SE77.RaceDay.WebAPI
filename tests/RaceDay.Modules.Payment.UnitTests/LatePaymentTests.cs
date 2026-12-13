using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using MediatR;
using RaceDay.Modules.Payment.Application;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Payment.UnitTests;

public class LatePaymentTests
{
    [Theory]
    [InlineData(PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Cancelled)]
    public void MarkPaid_Allows_Expired_Or_Cancelled_On_Late_Gateway_Confirmation(PaymentStatus initial)
    {
        var order = PaymentOrder.Create(Guid.NewGuid(), Guid.NewGuid(), 250_000m, "VND", 900123456);
        order.AttachCheckout("https://pay.example/late", "link-late");
        if (initial == PaymentStatus.Expired)
        {
            order.MarkExpired();
        }
        else
        {
            order.MarkCancelled();
        }

        var tx = order.MarkPaid("gw-late-1", "{\"code\":\"00\"}");

        Assert.Equal(PaymentStatus.Paid, order.Status);
        Assert.Equal("gw-late-1", order.TransactionReference);
        Assert.Equal($"pay-{order.OrderCode}", tx.TransactionCode);
    }

    [Fact]
    public void MarkPaid_Throws_When_Already_Refunded()
    {
        var order = PaymentOrder.Create(Guid.NewGuid(), Guid.NewGuid(), 250_000m, "VND", 900123457);
        order.MarkPaid("gw-1", "{}");
        order.MarkRefunded(250_000m, "ref-1", "{}");

        Assert.Throws<DomainException>(() => order.MarkPaid("gw-2", "{}"));
    }

    [Fact]
    public async Task SyncPayment_LiveExpiredOrder_ConfirmsPaid_When_PayOsReportsPaid()
    {
        var userId = Guid.NewGuid();
        var order = PaymentOrder.Create(Guid.NewGuid(), userId, 300_000m, "VND", 888999111);
        order.AttachCheckout("https://pay.example/expired", "pl-1");
        order.MarkExpired();

        var repo = new StubPaymentRepository(order);
        var gateway = new StubPayOsGateway(isMock: false, new PayOsPaymentLinkInfo(order.OrderCode, "PAID", "pl-1", "{\"status\":\"PAID\"}"));
        var mediator = new RecordingMediator(order);
        var user = new StubUser(userId, isAdmin: false);
        var uow = new StubUow();
        var config = new StubConfig();

        var handler = new SyncPaymentFromPayOsCommandHandler(repo, gateway, mediator, user, uow, config);
        var dto = await handler.Handle(new SyncPaymentFromPayOsCommand(order.Id), default);

        Assert.Equal("paid", dto.Status);
        Assert.True(mediator.ConfirmSent);
    }

    private sealed class StubPaymentRepository(PaymentOrder order) : IPaymentRepository
    {
        public Task<PaymentOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentOrder?>(id == order.Id ? order : null);
        public Task<PaymentOrder?> GetByOrderCodeAsync(long orderCode, CancellationToken cancellationToken = default) => Task.FromResult<PaymentOrder?>(null);
        public Task<PaymentOrder?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default) => GetByIdAsync(id, cancellationToken);
        public Task<PaymentOrder?> GetByOrderCodeForUpdateAsync(long orderCode, CancellationToken cancellationToken = default) => Task.FromResult<PaymentOrder?>(null);
        public Task<PaymentOrder?> GetPendingByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentOrder?>(null);
        public Task<PaymentOrder?> GetPendingByReferenceAsync(PaymentPurpose purpose, Guid referenceId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentOrder?>(null);
        public Task<PaymentOrder?> GetPaidByReferenceAsync(PaymentPurpose purpose, Guid referenceId, CancellationToken cancellationToken = default) => Task.FromResult<PaymentOrder?>(null);
        public Task AcquireReferenceLockAsync(Guid referenceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<PaymentOrder>> ListByUserAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PaymentOrder>>([]);
        public Task<IReadOnlyList<PaymentOrder>> ListChildrenAsync(Guid parentPaymentId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PaymentOrder>>([]);
        public Task AddAsync(PaymentOrder payment, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void AddTransaction(PaymentTransaction transaction) { }
        public void Update(PaymentOrder payment) { }
    }

    private sealed class StubPayOsGateway(bool isMock, PayOsPaymentLinkInfo? linkInfo) : IPayOsGateway
    {
        public bool IsMock => isMock;
        public Task<PayOsCreateResult> CreatePaymentLinkAsync(PayOsCreateRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<PayOsPaymentLinkInfo?> GetPaymentLinkAsync(long orderCode, CancellationToken cancellationToken = default)
            => Task.FromResult(linkInfo);
        public Task<PayOsRefundResult> RefundAsync(PayOsRefundRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public bool VerifyWebhookSignature(string rawBody, string? signatureHeader) => true;
    }

    private sealed class RecordingMediator(PaymentOrder order) : IMediator
    {
        public bool ConfirmSent { get; private set; }
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is ConfirmPaymentPaidCommand cmd)
            {
                ConfirmSent = true;
                order.MarkPaid(cmd.GatewayTransactionId, cmd.RawJson);
                return Task.FromResult((TResponse)(object)PaymentDtoMapper.ToDto(order));
            }
            throw new NotSupportedException();
        }
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private sealed class StubUser(Guid userId, bool isAdmin) : ICurrentUserAccessor
    {
        public Guid? UserId => userId;
        public bool IsInRole(string role) => isAdmin && string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubUow : IPaymentUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default) => action(cancellationToken);
    }

    private sealed class StubConfig : IConfiguration
    {
        public string? this[string key] { get => null; set { } }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IChangeToken GetReloadToken() => throw new NotSupportedException();
        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
    }
}
