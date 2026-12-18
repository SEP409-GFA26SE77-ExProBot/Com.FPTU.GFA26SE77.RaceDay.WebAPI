using MediatR;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Contracts.Events;
using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Application.Refunds;

public sealed record SaveRefundBankAccountCommand(Guid RefundId, BankAccountDto BankAccount)
    : IRequest<RefundRequestDto>;

public sealed class SaveRefundBankAccountCommandHandler(
    IRefundRequestRepository refunds,
    IFinanceUnitOfWork uow,
    ICurrentUserAccessor currentUser,
    IBankVerification bankVerification) : IRequestHandler<SaveRefundBankAccountCommand, RefundRequestDto>
{
    public async Task<RefundRequestDto> Handle(SaveRefundBankAccountCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var refund = await refunds.GetByIdAsync(request.RefundId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy yêu cầu hoàn tiền.");
        if (refund.UserId != userId)
            throw new DomainException("Yêu cầu hoàn tiền không thuộc về bạn.");
        var bank = request.BankAccount ?? throw new DomainException("Cần tài khoản nhận hoàn.");
        var verified = bankVerification.Resolve(userId, bank);
        refund.SetBankAccount(verified.BankName, verified.AccountNumber, verified.AccountHolderName, verified.Bin);
        refunds.Update(refund);
        await uow.SaveChangesAsync(cancellationToken);
        return ListMyRefundsQueryHandler.Map(refund);
    }
}

public sealed record ConfirmRefundTransferCommand(Guid RefundId, string ReceiptUrl)
    : IRequest<ManagerSystemErrorRefundDto>;

public sealed class ConfirmRefundTransferCommandHandler(
    IRefundRequestRepository refunds,
    IEventLedgerRepository ledgers,
    IPaymentFinancePort payments,
    IRegistrationCapacityPort capacity,
    IEventFinanceQuery events,
    IFinanceUnitOfWork uow,
    IPublisher publisher,
    ICurrentUserAccessor currentUser,
    IBankVerification? bankVerification = null) : IRequestHandler<ConfirmRefundTransferCommand, ManagerSystemErrorRefundDto>
{
    public async Task<ManagerSystemErrorRefundDto> Handle(ConfirmRefundTransferCommand request, CancellationToken cancellationToken)
    {
        ListSystemErrorRefundsQueryHandler.EnsureManagerOrAdmin(currentUser);
        var managerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var refund = await refunds.GetByIdAsync(request.RefundId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy yêu cầu hoàn tiền.");
        if (refund.Status == RefundRequestStatus.Refunded)
        {
            if (refund.ReceiptUrl != request.ReceiptUrl?.Trim())
                throw new DomainException("Yêu cầu đã hoàn tiền; không được thay biên nhận.");
            var binDone = refund.HasBankAccount && string.IsNullOrWhiteSpace(refund.Bin)
                ? await ListMyRefundsQueryHandler.TryResolveBinAsync(refund.BankName, null, bankVerification, cancellationToken)
                : refund.Bin;
            return ListMyRefundsQueryHandler.MapManager(refund,
                await events.GetRegistrationAsync(refund.RegistrationId, cancellationToken), binDone);
        }

        // Validate before touching other modules. The bank snapshot is frozen at approval.
        refund.ConfirmTransfer(managerId, request.ReceiptUrl);
        var ledger = await ledgers.GetByEventIdAsync(refund.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy sổ cái của giải.");
        ledger.CompleteRefund(refund.RefundAmount);
        var payment = await payments.GetByIdAsync(refund.PaymentId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giao dịch.");
        await RefundPaymentScope.CancelAsync(payment, capacity, cancellationToken);
        // Records an external transfer only: never calls the PayOS payout API.
        await payments.RecordManualRefundAsync(refund.PaymentId, refund.Id, refund.RefundAmount,
            refund.ReceiptUrl!, cancellationToken);
        ledgers.Update(ledger);
        refunds.Update(refund);
        await uow.SaveChangesAsync(cancellationToken);
        await publisher.Publish(new IntegrationEventOccurred(new RefundCompletedIntegrationEvent(
            refund.Id, refund.PaymentId, refund.RegistrationId, refund.EventId, refund.UserId,
            refund.RefundAmount)), cancellationToken);
        var binOut = refund.HasBankAccount && string.IsNullOrWhiteSpace(refund.Bin)
            ? await ListMyRefundsQueryHandler.TryResolveBinAsync(refund.BankName, null, bankVerification, cancellationToken)
            : refund.Bin;
        return ListMyRefundsQueryHandler.MapManager(refund,
            await events.GetRegistrationAsync(refund.RegistrationId, cancellationToken), binOut);
    }
}
