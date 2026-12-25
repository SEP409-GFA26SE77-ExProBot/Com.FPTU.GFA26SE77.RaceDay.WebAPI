using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Reports;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Reports;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

internal static class RunnerPrizeAccess
{
    /// <summary>Đăng ký của chính người gọi + dòng trúng giải của nó.</summary>
    public static async Task<(EventRegistration Registration, EventPrizeAward Award)> LoadAsync(
        Guid registrationId,
        IEventRegistrationRepository registrations,
        IEventPrizeAwardRepository prizeAwards,
        ICurrentUserAccessor currentUser,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var registration = await registrations.GetByIdAsync(registrationId, cancellationToken);
        if (registration is null || registration.TicketSuspended)
        {
            throw PrizeEvidenceService.Missing();
        }
        if (registration.RunnerUserId != userId)
        {
            throw new DomainException("Không có quyền với đăng ký.", "PRIZE_ACCESS_DENIED");
        }

        var award = await prizeAwards.GetByRegistrationIdAsync(registration.Id, cancellationToken)
            ?? throw PrizeEvidenceService.Missing();
        if (award.RunnerUserId != userId || award.EventId != registration.EventId)
            throw new DomainException("Không có quyền với giải thưởng.", "PRIZE_ACCESS_DENIED");
        return (registration, award);
    }
}

// ── VĐV nhập / sửa STK nhận tiền thưởng (A, C) ─────────────────────────────

public sealed record SubmitPrizeBankAccountCommand(
    Guid RegistrationId,
    string BankName,
    string AccountNumber,
    string AccountHolder) : IRequest<RegistrationPrizeDto>;

public sealed class SubmitPrizeBankAccountCommandValidator : AbstractValidator<SubmitPrizeBankAccountCommand>
{
    public SubmitPrizeBankAccountCommandValidator()
    {
        RuleFor(x => x.RegistrationId).NotEmpty();
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(EventPrizeAward.MaxBankNameLength);
        RuleFor(x => x.AccountNumber).NotEmpty().MaximumLength(EventPrizeAward.MaxAccountNumberLength);
        RuleFor(x => x.AccountHolder).NotEmpty().MaximumLength(EventPrizeAward.MaxAccountHolderLength);
    }
}

public sealed class SubmitPrizeBankAccountCommandHandler(
    IEventRegistrationRepository registrations,
    IEventPrizeAwardRepository prizeAwards,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) : IRequestHandler<SubmitPrizeBankAccountCommand, RegistrationPrizeDto>
{
    public async Task<RegistrationPrizeDto> Handle(SubmitPrizeBankAccountCommand request, CancellationToken cancellationToken)
    {
        var (registration, award) = await RunnerPrizeAccess.LoadAsync(
            request.RegistrationId, registrations, prizeAwards, currentUser, cancellationToken);
        award.SubmitBankAccount(request.BankName, request.AccountNumber, request.AccountHolder,
            clock.GetUtcNow().UtcDateTime);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.PrizeBankAccountSubmitted, registration.RunnerUserId!.Value,
            "PrizeAward", award.Id,
            new { award.EventId, registrationId = registration.Id, award.BankName }, cancellationToken);
        return PrizeApi.ToRunnerDto(award);
    }
}

// ── VĐV xác nhận đã nhận tiền (B → cuối) ─────────────────────────────────────

public sealed record ConfirmPrizeReceivedCommand(Guid RegistrationId, IReadOnlyList<string> EvidenceLinks) : IRequest<RegistrationPrizeDto>;

public sealed class ConfirmPrizeReceivedCommandHandler(
    IEventRegistrationRepository registrations,
    IEventPrizeAwardRepository prizeAwards,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    PrizeEvidenceService evidence,
    TimeProvider clock) : IRequestHandler<ConfirmPrizeReceivedCommand, RegistrationPrizeDto>
{
    public async Task<RegistrationPrizeDto> Handle(ConfirmPrizeReceivedCommand request, CancellationToken cancellationToken)
    {
        var (registration, award) = await RunnerPrizeAccess.LoadAsync(
            request.RegistrationId, registrations, prizeAwards, currentUser, cancellationToken);
        var files = await evidence.ResolveAsync(award, PrizeEvidence.Receipt, request.EvidenceLinks, cancellationToken);
        award.ConfirmReceived(clock.GetUtcNow().UtcDateTime, files);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.PrizeReceivedConfirmed, registration.RunnerUserId!.Value,
            "PrizeAward", award.Id, new { award.EventId, registrationId = registration.Id, award.Amount },
            cancellationToken);
        return PrizeApi.ToRunnerDto(award);
    }
}

// ── VĐV báo chưa nhận được tiền (B → C): gửi Manager (báo cáo) + BTC (khiếu nại) ──

public sealed record ReportPrizeNotReceivedCommand(
    Guid RegistrationId,
    string? Note,
    IReadOnlyList<string>? EvidenceLinks) : IRequest<RegistrationPrizeDto>;

public sealed class ReportPrizeNotReceivedCommandValidator : AbstractValidator<ReportPrizeNotReceivedCommand>
{
    public const int MaxNoteLength = 500;

    public ReportPrizeNotReceivedCommandValidator()
    {
        RuleFor(x => x.RegistrationId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(MaxNoteLength);
        RuleFor(x => x.EvidenceLinks!.Count).LessThanOrEqualTo(EventReport.MaxEvidenceLinks)
            .When(x => x.EvidenceLinks is not null);
    }
}

public sealed class ReportPrizeNotReceivedCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventPrizeAwardRepository prizeAwards,
    IEventReportRepository reports,
    IEventComplaintRepository complaints,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    PrizeEvidenceService evidence,
    TimeProvider clock) : IRequestHandler<ReportPrizeNotReceivedCommand, RegistrationPrizeDto>
{
    /// <summary>Tiêu đề cố định — UserWeb dùng để nhận ra báo cáo / khiếu nại này.</summary>
    public const string Title = "Người chạy chưa nhận thưởng";

    public async Task<RegistrationPrizeDto> Handle(ReportPrizeNotReceivedCommand request, CancellationToken cancellationToken)
    {
        var (registration, award) = await RunnerPrizeAccess.LoadAsync(
            request.RegistrationId, registrations, prizeAwards, currentUser, cancellationToken);
        var race = await events.GetByIdWithDetailsAsync(registration.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var distance = race.GetDistance(registration.DistanceId);
        var now = clock.GetUtcNow().UtcDateTime;

        var links = request.EvidenceLinks ?? [];
        var references = links.Where(PrizeEvidenceService.IsResultsPage).ToArray();
        var files = await evidence.ResolveAsync(award, PrizeEvidence.Dispute,
            links.Where(l => !PrizeEvidenceService.IsResultsPage(l)).ToArray(), cancellationToken);
        award.ReportNotReceived(now, files);
        var attempt = award.NotReceivedCount;

        var note = request.Note?.Trim();
        var content = string.Join('\n', new[]
        {
            $"VĐV {registration.FullName}{(string.IsNullOrWhiteSpace(registration.BibNumber) ? string.Empty : $" (BIB {registration.BibNumber})")} "
                + $"trúng «{award.Title}» cự ly {distance.Name} tại giải {race.Name} "
                + $"({award.Amount:#,0} VNĐ). BTC đã xác nhận chuyển tiền nhưng VĐV chưa nhận được.",
            $"Tài khoản nhận: {award.BankName} · {award.BankAccountNumber} · {award.BankAccountHolder}",
            string.IsNullOrWhiteSpace(note) ? string.Empty : $"Ghi chú: {note}",
            $"Mã đăng ký: {registration.Id}",
            files.Count == 0 ? string.Empty : $"Minh chứng: {award.Id}, lần {attempt}"
        }.Where(x => x.Length > 0));

        var report = EventReport.Create(
            race.Id, registration.RunnerUserId!.Value, registration.Id, registration.FullName, registration.Email,
            EventReportCategory.Organization, Title, content, references, now);
        var complaint = EventComplaint.Create(
            race.Id, distance.Id, registration.RunnerUserId!.Value, Title, content, references, ComplaintCategory.Organization);

        // Freeze the attempt before a subsequent transfer. Only persisted, attached files are referenced.
        var ids = award.Evidence.Where(f => f.Attempt == attempt && f.AttachedAtUtc != null
            && f.Purpose == PrizeEvidence.Payment).Select(f => f.Id).Concat(files.Select(f => f.Id)).ToArray();
        var link = new PrizeDisputeLink(award.Id, registration.Id, attempt, ids, references);
        report.LinkPrizeDispute(link);
        complaint.LinkPrizeDispute(link);

        await reports.AddAsync(report, cancellationToken);
        await complaints.AddAsync(complaint, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await eventBus.PublishAsync(
            new EventReportSubmittedIntegrationEvent(report.Id, race.Id, race.Name, registration.RunnerUserId!.Value,
                EventReportCategories.ToApi(report.Category)),
            cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.PrizeNotReceivedReported, registration.RunnerUserId!.Value,
            "PrizeAward", award.Id,
            new { award.EventId, registrationId = registration.Id, reportId = report.Id, complaintId = complaint.Id, attempt },
            cancellationToken);
        return PrizeApi.ToRunnerDto(award);
    }
}
