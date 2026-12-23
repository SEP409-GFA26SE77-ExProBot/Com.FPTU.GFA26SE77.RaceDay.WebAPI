using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

/// <summary>Một VĐV trúng giải trên trang "Trao giải" của BTC. status = notified | paid | not_received | received.</summary>
public sealed record OrganizerPrizeAwardDto(
    Guid Id,
    Guid RegistrationId,
    Guid DistanceId,
    string DistanceName,
    string Gender,
    int Rank,
    string Title,
    decimal Amount,
    string? Reward,
    string Status,
    string RunnerName,
    string? BibNumber,
    string Email,
    string Phone,
    string? BankName,
    string? BankAccountNumber,
    string? BankAccountHolder,
    DateTime NotifiedAtUtc,
    DateTime? BankUpdatedAtUtc,
    DateTime? PaidAtUtc,
    DateTime? NotReceivedAtUtc,
    int NotReceivedCount,
    DateTime? ReceivedAtUtc,
    bool CanConfirmPaid) : IPrizeEvidenceLinks
{
    public string[] PaymentEvidenceLinks { get; init; } = [];
    public string[] ReceiptEvidenceLinks { get; init; } = [];
    public string[] DisputeEvidenceLinks { get; init; } = [];
}

public sealed record OrganizerPrizeDistanceDto(
    Guid DistanceId,
    string Name,
    double DistanceKm,
    bool ResultsPublished,
    DateTime? ResultsPublishedAtUtc,
    int PrizeCount);

public sealed record OrganizerPrizeAwardsDto(
    IReadOnlyList<OrganizerPrizeAwardDto> Items,
    IReadOnlyList<OrganizerPrizeDistanceDto> Distances);

internal static class OrganizerPrizeAccess
{
    public static async Task<RaceEvent> LoadEventAsync(
        Guid eventId, IRaceEventRepository events, ICurrentUserAccessor currentUser, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.", "PRIZE_ACCESS_DENIED");
        }

        return race;
    }

    public static OrganizerPrizeAwardDto ToDto(EventPrizeAward a, RaceEvent race, EventRegistration? registration)
    {
        var distanceName = race.Distances.FirstOrDefault(d => d.Id == a.DistanceId)?.Name ?? string.Empty;
        return new OrganizerPrizeAwardDto(
            a.Id,
            a.RegistrationId,
            a.DistanceId,
            distanceName,
            PrizeApi.ToApi(a.Gender),
            a.Rank,
            a.Title,
            a.Amount,
            a.Reward,
            PrizeApi.ToApi(a.Status),
            registration?.FullName ?? string.Empty,
            registration?.BibNumber,
            registration?.Email ?? string.Empty,
            registration?.Phone ?? string.Empty,
            a.BankName,
            a.BankAccountNumber,
            a.BankAccountHolder,
            a.NotifiedAtUtc,
            a.BankUpdatedAtUtc,
            a.PaidAtUtc,
            a.NotReceivedAtUtc,
            a.NotReceivedCount,
            a.ReceivedAtUtc,
            a.CanConfirmPaid)
        {
            PaymentEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Payment),
            ReceiptEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Receipt),
            DisputeEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Dispute)
        };
    }
}

public sealed record ListOrganizerPrizeAwardsQuery(Guid EventId) : IRequest<OrganizerPrizeAwardsDto>;

public sealed class ListOrganizerPrizeAwardsQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventPrizeRepository prizes,
    IEventPrizeAwardRepository prizeAwards,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListOrganizerPrizeAwardsQuery, OrganizerPrizeAwardsDto>
{
    public async Task<OrganizerPrizeAwardsDto> Handle(ListOrganizerPrizeAwardsQuery request, CancellationToken cancellationToken)
    {
        var race = await OrganizerPrizeAccess.LoadEventAsync(request.EventId, events, currentUser, cancellationToken);
        var awards = await prizeAwards.ListByEventAsync(race.Id, cancellationToken);
        var eventPrizes = await prizes.ListByEventAsync(race.Id, cancellationToken);
        var regs = (await registrations.ListByEventAsync(race.Id, cancellationToken)).ToDictionary(r => r.Id);

        var items = awards
            .Select(a => OrganizerPrizeAccess.ToDto(a, race, regs.GetValueOrDefault(a.RegistrationId)))
            .ToList();
        var distances = race.Distances
            .OrderBy(d => d.DistanceKm)
            .ThenBy(d => d.Name)
            .Select(d => new OrganizerPrizeDistanceDto(
                d.Id, d.Name, d.DistanceKm, d.ResultsPublished, d.ResultsPublishedAtUtc,
                eventPrizes.Count(p => p.DistanceId == d.Id)))
            .ToList();
        return new OrganizerPrizeAwardsDto(items, distances);
    }
}

/// <summary>BTC xác nhận đã chuyển tiền thưởng: A → B hoặc C → B.</summary>
public sealed record ConfirmPrizePaidCommand(Guid EventId, Guid AwardId, IReadOnlyList<string> EvidenceLinks) : IRequest<OrganizerPrizeAwardDto>;

public sealed class ConfirmPrizePaidCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventPrizeAwardRepository prizeAwards,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    PrizeEvidenceService evidence,
    TimeProvider clock) : IRequestHandler<ConfirmPrizePaidCommand, OrganizerPrizeAwardDto>
{
    public async Task<OrganizerPrizeAwardDto> Handle(ConfirmPrizePaidCommand request, CancellationToken cancellationToken)
    {
        var race = await OrganizerPrizeAccess.LoadEventAsync(request.EventId, events, currentUser, cancellationToken);
        var award = await prizeAwards.GetByIdAsync(request.AwardId, cancellationToken);
        if (award is null || award.EventId != race.Id)
        {
            throw PrizeEvidenceService.Missing();
        }

        var actor = currentUser.UserId!.Value;
        var files = await evidence.ResolveAsync(award, PrizeEvidence.Payment, request.EvidenceLinks, cancellationToken);
        award.ConfirmPaid(actor, clock.GetUtcNow().UtcDateTime, files);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.PrizePaidConfirmed, actor, "PrizeAward", award.Id,
            new
            {
                award.EventId,
                award.RegistrationId,
                award.Title,
                award.Amount,
                award.BankName,
                accountLast4 = award.BankAccountNumber is { Length: > 4 } n ? n[^4..] : award.BankAccountNumber
            },
            cancellationToken);

        var registration = await registrations.GetByIdAsync(award.RegistrationId, cancellationToken);
        return OrganizerPrizeAccess.ToDto(award, race, registration);
    }
}
