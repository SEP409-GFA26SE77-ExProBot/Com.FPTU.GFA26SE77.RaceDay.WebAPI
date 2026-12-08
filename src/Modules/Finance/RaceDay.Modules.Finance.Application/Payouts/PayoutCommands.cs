using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Domain.Payouts;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Application.Payouts;

public sealed record ListPayoutRequestsQuery(Guid? EventId) : IRequest<IReadOnlyList<PayoutRequestDto>>;

public sealed class ListPayoutRequestsQueryHandler(
    IPayoutRequestRepository payouts,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListPayoutRequestsQuery, IReadOnlyList<PayoutRequestDto>>
{
    public async Task<IReadOnlyList<PayoutRequestDto>> Handle(ListPayoutRequestsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var list = await payouts.ListByOrganizerAsync(userId, request.EventId, cancellationToken);
        return list.Select(Map).ToList();
    }

    internal static PayoutRequestDto Map(PayoutRequest p) => new(
        p.Id,
        p.EventId,
        p.EventName,
        p.Amount,
        p.Note,
        p.Status.ToString().ToLowerInvariant(),
        p.RejectReason,
        new BankAccountDto(p.BankName, p.AccountNumber, p.AccountHolderName, p.Branch, p.TransferNote, p.Bin),
        p.CreatedAtUtc,
        p.UpdatedAtUtc,
        p.TransferredAtUtc,
        p.ReceiptUrl);
}

public sealed record CreatePayoutCommand(CreatePayoutRequestDto Body) : IRequest<PayoutRequestDto>;

public sealed class CreatePayoutCommandValidator : AbstractValidator<CreatePayoutCommand>
{
    public CreatePayoutCommandValidator()
    {
        RuleFor(x => x.Body.EventId).NotEmpty();
        RuleFor(x => x.Body.Amount).GreaterThan(0).LessThanOrEqualTo(9999999999999m)
            .Must(amount => amount == decimal.Truncate(amount));
    }
}

public sealed class CreatePayoutCommandHandler(
    IEventLedgerRepository ledgers,
    IPayoutRequestRepository payouts,
    IOrganizerBankAccountRepository banks,
    IPlatformFinanceSettingsRepository settingsRepo,
    IEventFinanceQuery events,
    IFinanceUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<CreatePayoutCommand, PayoutRequestDto>
{
    public async Task<PayoutRequestDto> Handle(CreatePayoutCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var body = request.Body;
        var ev = await events.GetEventAsync(body.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (ev.OrganizerUserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var settings = await settingsRepo.GetAsync(cancellationToken);
        if (body.Amount < settings.MinPayoutAmount)
        {
            throw new DomainException($"Số tiền rút tối thiểu {settings.MinPayoutAmount:N0}₫.");
        }

        var bank = await banks.GetByUserAsync(userId, cancellationToken);
        if (bank?.VerifiedAtUtc is null || string.IsNullOrWhiteSpace(bank.Bin))
            throw new DomainException("Vui lòng kiểm tra và lưu tài khoản ngân hàng tại Ví & giải ngân trước khi gửi yêu cầu.");
        var bankName = bank.BankName;
        var accountNumber = bank.AccountNumber;
        var holder = bank.AccountHolderName;
        var branch = bank.Branch;
        var note = bank.TransferNote;

        var ledger = await ledgers.GetByEventIdAsync(body.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy túi tiền của giải (chưa có vé paid).");
        var dto = LedgerCalculator.ToDto(ledger, settings, ev);
        if (dto.AvailableToWithdraw <= 0)
        {
            throw new DomainException(
                dto.WithdrawPhase == LedgerCalculator.PhaseTooEarly
                    ? "Chưa tới đợt tạm ứng T-4 tuần — chưa thể xin giải ngân."
                    : "Không còn số dư khả dụng để giải ngân trên túi giải này.");
        }

        if (body.Amount > dto.AvailableToWithdraw)
        {
            throw new DomainException(
                $"Vượt khả dụng của giải này ({dto.AvailableToWithdraw:N0}₫, phase={dto.WithdrawPhase}). Không lấy tiền từ giải khác.");
        }

        ledger.ReservePayout(body.Amount);
        ledgers.Update(ledger);

        var payout = PayoutRequest.Create(
            body.EventId,
            userId,
            ev.Name,
            body.Amount,
            body.Note,
            bankName,
            accountNumber,
            holder,
            string.IsNullOrWhiteSpace(branch) ? null : branch,
            string.IsNullOrWhiteSpace(note) ? null : note, bank.Bin);
        await payouts.AddAsync(payout, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return ListPayoutRequestsQueryHandler.Map(payout);
    }
}
