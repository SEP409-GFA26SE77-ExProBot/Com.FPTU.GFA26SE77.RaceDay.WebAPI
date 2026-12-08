using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

internal static class PrizeAuthHelper
{
    public static async Task<RaceEvent> EnsureOrganizerEventAsync(
        Guid eventId,
        IRaceEventRepository events,
        ICurrentUserAccessor currentUser,
        CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, ct)
            ?? throw new DomainException("Không tìm thấy giải đấu.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không có quyền quản lý giải thưởng của giải này.");
        }

        return race;
    }

    public static string BuildAwardsUrl(IConfiguration? config)
    {
        var baseUrl = (config?["PublicApp:BaseUrl"]
            ?? config?["Frontend:UserWebUrl"]
            ?? "http://localhost:3000").TrimEnd('/');
        return $"{baseUrl}/awards";
    }
}

// ─── Prize Tiers ───────────────────────────────────────────

public sealed record GetOrganizerPrizeTiersQuery(Guid EventId) : IRequest<EventPrizeTiersResponseDto>;

public sealed class GetOrganizerPrizeTiersQueryHandler(
    IRaceEventRepository events,
    IEventPrizeTierRepository tiers,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetOrganizerPrizeTiersQuery, EventPrizeTiersResponseDto>
{
    public async Task<EventPrizeTiersResponseDto> Handle(GetOrganizerPrizeTiersQuery request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var list = await tiers.ListByEventAsync(race.Id, ct);
        var distMap = race.Distances.ToDictionary(d => d.Id, d => d.Name);

        var dtos = list
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Rank)
            .Select(t => new EventPrizeTierDto(
                t.Id,
                t.EventId,
                t.DistanceId,
                t.DistanceId.HasValue && distMap.TryGetValue(t.DistanceId.Value, out var dn) ? dn : null,
                PrizeMappings.ToApi(t.GenderGroup),
                t.Rank,
                t.Title,
                t.CashAmount,
                t.ItemReward,
                t.Currency,
                t.SortOrder))
            .ToList();

        return new EventPrizeTiersResponseDto(
            race.Id,
            dtos.Sum(x => x.CashAmount),
            "VND",
            dtos);
    }
}

public sealed record SaveOrganizerPrizeTiersCommand(
    Guid EventId,
    IReadOnlyList<SavePrizeTierInput> Tiers) : IRequest<EventPrizeTiersResponseDto>;

public sealed class SaveOrganizerPrizeTiersCommandValidator : AbstractValidator<SaveOrganizerPrizeTiersCommand>
{
    public SaveOrganizerPrizeTiersCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Tiers).NotNull();
        RuleFor(x => x.Tiers.Count).LessThanOrEqualTo(100)
            .WithMessage("Tối đa 100 hạng mục giải thưởng cho mỗi giải.");
    }
}

public sealed class SaveOrganizerPrizeTiersCommandHandler(
    IRaceEventRepository events,
    IEventPrizeTierRepository tiers,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<SaveOrganizerPrizeTiersCommand, EventPrizeTiersResponseDto>
{
    public async Task<EventPrizeTiersResponseDto> Handle(SaveOrganizerPrizeTiersCommand request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var distMap = race.Distances.ToDictionary(d => d.Id, d => d.Name);

        var entities = new List<EventPrizeTier>(request.Tiers.Count);
        for (var i = 0; i < request.Tiers.Count; i++)
        {
            var input = request.Tiers[i];
            if (input.DistanceId.HasValue && !distMap.ContainsKey(input.DistanceId.Value))
            {
                throw new DomainException("Cự ly trong cơ cấu giải thưởng không thuộc giải này.");
            }

            entities.Add(EventPrizeTier.Create(
                race.Id,
                input.DistanceId,
                PrizeMappings.ParseGenderGroup(input.GenderGroup),
                input.Rank,
                input.Title,
                input.CashAmount,
                input.ItemReward,
                i,
                "VND"));
        }

        await tiers.ReplaceEventTiersAsync(race.Id, entities, ct);
        await uow.SaveChangesAsync(ct);

        var dtos = entities
            .Select(t => new EventPrizeTierDto(
                t.Id,
                t.EventId,
                t.DistanceId,
                t.DistanceId.HasValue && distMap.TryGetValue(t.DistanceId.Value, out var dn) ? dn : null,
                PrizeMappings.ToApi(t.GenderGroup),
                t.Rank,
                t.Title,
                t.CashAmount,
                t.ItemReward,
                t.Currency,
                t.SortOrder))
            .ToList();

        return new EventPrizeTiersResponseDto(
            race.Id,
            dtos.Sum(x => x.CashAmount),
            "VND",
            dtos);
    }
}

// ─── Summary & Suggestions ─────────────────────────────────

public sealed record GetOrganizerPrizeSummaryQuery(Guid EventId) : IRequest<EventPrizeSummaryDto>;

public sealed class GetOrganizerPrizeSummaryQueryHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetOrganizerPrizeSummaryQuery, EventPrizeSummaryDto>
{
    public async Task<EventPrizeSummaryDto> Handle(GetOrganizerPrizeSummaryQuery request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var stats = await awards.GetEventStatsAsync(race.Id, ct);
        return new EventPrizeSummaryDto(
            race.Id,
            race.Name,
            "VND",
            stats.PlannedBudget,
            stats.AwardedTotal,
            stats.PaidTotal,
            stats.PendingPayTotal,
            stats.TierCount,
            stats.AwardCount,
            stats.BankSubmittedCount,
            stats.PaidCount,
            stats.ConfirmedCount);
    }
}

public sealed record SuggestPrizeAwardsQuery(Guid EventId) : IRequest<IReadOnlyList<SuggestedPrizeAwardDto>>;

public sealed class SuggestPrizeAwardsQueryHandler(
    IRaceEventRepository events,
    IEventPrizeTierRepository tiers,
    IEventPrizeAwardRepository awards,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser) : IRequestHandler<SuggestPrizeAwardsQuery, IReadOnlyList<SuggestedPrizeAwardDto>>
{
    public async Task<IReadOnlyList<SuggestedPrizeAwardDto>> Handle(SuggestPrizeAwardsQuery request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var tierList = await tiers.ListByEventAsync(race.Id, ct);
        if (tierList.Count == 0)
        {
            return Array.Empty<SuggestedPrizeAwardDto>();
        }

        var regs = await registrations.ListByEventAsync(race.Id, ct);
        var finished = regs
            .Where(r => r.Status == RegistrationStatus.Finished
                        && r.RaceStatus == RaceStatus.Finished
                        && r.ResultSeconds.HasValue)
            .ToList();

        var existing = await awards.ListActiveByEventAsync(race.Id, ct);
        var existingByRegAndTier = existing
            .Select(a => (a.RegistrationId, a.PrizeTierId, a.DistanceId, a.Rank))
            .ToHashSet();

        var distMap = race.Distances.ToDictionary(d => d.Id, d => d.Name);
        var suggestions = new List<SuggestedPrizeAwardDto>();

        foreach (var tier in tierList.OrderBy(t => t.SortOrder).ThenBy(t => t.Rank))
        {
            var genderFilter = tier.GenderGroup switch
            {
                PrizeGenderGroup.Male => "Male",
                PrizeGenderGroup.Female => "Female",
                _ => null
            };

            var pool = finished
                .Where(r => !tier.DistanceId.HasValue || r.DistanceId == tier.DistanceId.Value)
                .Where(r => LeaderboardRanking.MatchesGender(r.Gender, genderFilter))
                .OrderBy(r => r.ResultSeconds!.Value)
                .ThenBy(r => r.FinishedAtUtc ?? DateTime.MaxValue)
                .ThenBy(r => r.Id)
                .ToList();

            var index = tier.Rank - 1;
            if (index < 0 || index >= pool.Count)
            {
                continue;
            }

            var winner = pool[index];
            var already = existingByRegAndTier.Any(x =>
                x.RegistrationId == winner.Id
                && (x.PrizeTierId == tier.Id || (x.DistanceId == winner.DistanceId && x.Rank == tier.Rank)));

            suggestions.Add(new SuggestedPrizeAwardDto(
                tier.Id,
                winner.DistanceId,
                distMap.TryGetValue(winner.DistanceId, out var dn) ? dn : "Cự ly",
                winner.Id,
                winner.UserId,
                winner.FullName,
                winner.Email,
                winner.BibNumber,
                winner.Gender,
                tier.Rank,
                winner.ResultSeconds,
                tier.Title,
                tier.CashAmount,
                tier.ItemReward,
                already));
        }

        return suggestions;
    }
}

// ─── Organizer Awards List / Grant / Mark Paid / Cancel ────

public sealed record ListOrganizerPrizeAwardsQuery(
    Guid EventId,
    Guid? DistanceId,
    string? Status,
    string? Search,
    int Page = 1,
    int PageSize = 10) : IRequest<OrganizerPrizeAwardsPagedDto>;

public sealed class ListOrganizerPrizeAwardsQueryHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListOrganizerPrizeAwardsQuery, OrganizerPrizeAwardsPagedDto>
{
    public async Task<OrganizerPrizeAwardsPagedDto> Handle(ListOrganizerPrizeAwardsQuery request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var safePage = Math.Max(1, request.Page);
        var safeSize = Math.Clamp(request.PageSize, 1, 100);

        var (items, total) = await awards.SearchByEventPagedAsync(
            race.Id, request.DistanceId, request.Status, request.Search, safePage, safeSize, ct);
        var stats = await awards.GetEventStatsAsync(race.Id, ct);

        return new OrganizerPrizeAwardsPagedDto(
            items.Select(a => PrizeMappings.ToDto(a, race.Name)).ToList(),
            safePage,
            safeSize,
            total,
            new EventPrizeSummaryDto(
                race.Id,
                race.Name,
                "VND",
                stats.PlannedBudget,
                stats.AwardedTotal,
                stats.PaidTotal,
                stats.PendingPayTotal,
                stats.TierCount,
                stats.AwardCount,
                stats.BankSubmittedCount,
                stats.PaidCount,
                stats.ConfirmedCount));
    }
}

public sealed record GrantPrizeAwardsCommand(
    Guid EventId,
    IReadOnlyList<GrantPrizeAwardInput> Items) : IRequest<IReadOnlyList<EventPrizeAwardDto>>;

public sealed class GrantPrizeAwardsCommandValidator : AbstractValidator<GrantPrizeAwardsCommand>
{
    public GrantPrizeAwardsCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Items).NotEmpty().WithMessage("Vui lòng chọn ít nhất 1 VĐV để trao giải.");
        RuleFor(x => x.Items.Count).LessThanOrEqualTo(100);
    }
}

public sealed class GrantPrizeAwardsCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventPrizeAwardRepository awards,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser,
    IEmailSender? emailSender = null,
    IConfiguration? configuration = null,
    ILogger<GrantPrizeAwardsCommandHandler>? logger = null) : IRequestHandler<GrantPrizeAwardsCommand, IReadOnlyList<EventPrizeAwardDto>>
{
    public async Task<IReadOnlyList<EventPrizeAwardDto>> Handle(GrantPrizeAwardsCommand request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var actorId = currentUser.UserId!.Value;
        var distMap = race.Distances.ToDictionary(d => d.Id, d => d.Name);

        var existingActive = await awards.ListActiveByEventAsync(race.Id, ct);
        var created = new List<EventPrizeAward>();

        foreach (var item in request.Items)
        {
            if (!distMap.TryGetValue(item.DistanceId, out var distName))
            {
                throw new DomainException("Cự ly không thuộc giải này.");
            }

            var reg = await registrations.GetByIdAsync(item.RegistrationId, ct)
                ?? throw new DomainException("Không tìm thấy đăng ký VĐV.");
            if (reg.EventId != race.Id)
            {
                throw new DomainException("Đăng ký VĐV không thuộc giải đấu này.");
            }

            var isDup = existingActive.Any(a =>
                a.RegistrationId == reg.Id
                && ((item.PrizeTierId.HasValue && a.PrizeTierId == item.PrizeTierId)
                    || string.Equals(a.PrizeTitle, item.PrizeTitle.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (isDup)
            {
                continue;
            }

            var award = EventPrizeAward.Create(
                race.Id,
                item.DistanceId,
                item.PrizeTierId,
                reg.Id,
                reg.UserId,
                reg.FullName,
                reg.Email,
                reg.BibNumber,
                distName,
                reg.Gender,
                item.Rank,
                item.PrizeTitle,
                item.CashAmount,
                item.ItemReward,
                actorId,
                "VND");

            created.Add(award);
        }

        if (created.Count == 0)
        {
            throw new DomainException("Các VĐV đã chọn đều đã được trao hạng mục giải thưởng này trước đó.");
        }

        await awards.AddRangeAsync(created, ct);
        await uow.SaveChangesAsync(ct);

        if (emailSender is not null)
        {
            var awardsUrl = PrizeAuthHelper.BuildAwardsUrl(configuration);
            foreach (var award in created.Where(a => !string.IsNullOrWhiteSpace(a.RunnerEmail)))
            {
                try
                {
                    var (subject, html, plain) = PrizeEmailTemplates.BuildAwardGrantedEmail(
                        award.RunnerName,
                        race.Name,
                        award.DistanceName,
                        award.BibNumber,
                        award.Rank,
                        award.PrizeTitle,
                        award.CashAmount,
                        award.ItemReward,
                        award.Currency,
                        awardsUrl);
                    await emailSender.SendAsync(new EmailMessage(award.RunnerEmail, subject, html, plain), ct);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Gửi email thông báo trao giải thất bại cho AwardId={AwardId}", award.Id);
                }
            }
        }

        return created.Select(a => PrizeMappings.ToDto(a, race.Name)).ToList();
    }
}

public sealed record MarkPrizeAwardPaidCommand(
    Guid EventId,
    Guid AwardId,
    string? PaymentMethod,
    string? TransferReference,
    string? ReceiptUrl,
    string? Note) : IRequest<EventPrizeAwardDto>;

public sealed class MarkPrizeAwardPaidCommandHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser,
    IEmailSender? emailSender = null,
    IConfiguration? configuration = null,
    ILogger<MarkPrizeAwardPaidCommandHandler>? logger = null) : IRequestHandler<MarkPrizeAwardPaidCommand, EventPrizeAwardDto>
{
    public async Task<EventPrizeAwardDto> Handle(MarkPrizeAwardPaidCommand request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var award = await awards.GetByIdAsync(request.AwardId, ct)
            ?? throw new DomainException("Không tìm thấy bản ghi trao giải.");
        if (award.EventId != race.Id)
        {
            throw new DomainException("Bản ghi trao giải không thuộc giải này.");
        }

        award.MarkPaid(
            currentUser.UserId!.Value,
            request.PaymentMethod,
            request.TransferReference,
            request.ReceiptUrl,
            request.Note);

        awards.Update(award);
        await uow.SaveChangesAsync(ct);

        if (emailSender is not null && !string.IsNullOrWhiteSpace(award.RunnerEmail))
        {
            try
            {
                var awardsUrl = PrizeAuthHelper.BuildAwardsUrl(configuration);
                var (subject, html, plain) = PrizeEmailTemplates.BuildAwardPaidEmail(
                    award.RunnerName,
                    race.Name,
                    award.PrizeTitle,
                    award.CashAmount,
                    award.ItemReward,
                    award.Currency,
                    award.PaymentMethod,
                    award.TransferReference,
                    award.PaidNote,
                    awardsUrl);
                await emailSender.SendAsync(new EmailMessage(award.RunnerEmail, subject, html, plain), ct);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Gửi email xác nhận chi thưởng thất bại cho AwardId={AwardId}", award.Id);
            }
        }

        return PrizeMappings.ToDto(award, race.Name);
    }
}

public sealed record CancelPrizeAwardCommand(
    Guid EventId,
    Guid AwardId,
    string? Reason) : IRequest<EventPrizeAwardDto>;

public sealed class CancelPrizeAwardCommandHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<CancelPrizeAwardCommand, EventPrizeAwardDto>
{
    public async Task<EventPrizeAwardDto> Handle(CancelPrizeAwardCommand request, CancellationToken ct)
    {
        var race = await PrizeAuthHelper.EnsureOrganizerEventAsync(request.EventId, events, currentUser, ct);
        var award = await awards.GetByIdAsync(request.AwardId, ct)
            ?? throw new DomainException("Không tìm thấy bản ghi trao giải.");
        if (award.EventId != race.Id)
        {
            throw new DomainException("Bản ghi trao giải không thuộc giải này.");
        }

        award.Cancel(request.Reason);
        awards.Update(award);
        await uow.SaveChangesAsync(ct);
        return PrizeMappings.ToDto(award, race.Name);
    }
}

// ─── Runner Prize Awards ───────────────────────────────────

public sealed record ListMyPrizeAwardsQuery(
    string? Status = null,
    int Page = 1,
    int PageSize = 10) : IRequest<RunnerPrizeAwardsPagedDto>;

public sealed class ListMyPrizeAwardsQueryHandler(
    IEventPrizeAwardRepository awards,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListMyPrizeAwardsQuery, RunnerPrizeAwardsPagedDto>
{
    public async Task<RunnerPrizeAwardsPagedDto> Handle(ListMyPrizeAwardsQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var safePage = Math.Max(1, request.Page);
        var safeSize = Math.Clamp(request.PageSize, 1, 100);

        var (rows, total) = await awards.SearchByRunnerPagedAsync(userId, request.Status, safePage, safeSize, ct);
        var stats = await awards.GetRunnerStatsAsync(userId, ct);

        return new RunnerPrizeAwardsPagedDto(
            rows.Select(r => PrizeMappings.ToDto(r.Award, r.EventName)).ToList(),
            safePage,
            safeSize,
            total,
            stats.TotalReceivedAmount,
            stats.PendingAmount,
            stats.TotalAwards,
            stats.PaidCount,
            stats.ConfirmedCount,
            stats.AwaitingBankCount,
            "VND");
    }
}

public sealed record SubmitRunnerAwardBankInfoCommand(
    Guid AwardId,
    string BankName,
    string BankAccountNumber,
    string BankAccountHolder,
    string? BankNote = null,
    bool ApplyToAllPending = false) : IRequest<EventPrizeAwardDto>;

public sealed class SubmitRunnerAwardBankInfoCommandHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<SubmitRunnerAwardBankInfoCommand, EventPrizeAwardDto>
{
    public async Task<EventPrizeAwardDto> Handle(SubmitRunnerAwardBankInfoCommand request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var award = await awards.GetByIdAsync(request.AwardId, ct)
            ?? throw new DomainException("Không tìm thấy giải thưởng.");
        if (award.RunnerUserId != userId)
        {
            throw new DomainException("Bạn không phải người nhận giải thưởng này.");
        }

        award.SubmitBankInfo(request.BankName, request.BankAccountNumber, request.BankAccountHolder, request.BankNote);
        awards.Update(award);

        if (request.ApplyToAllPending)
        {
            var others = await awards.ListPendingBankByRunnerAsync(userId, ct);
            foreach (var other in others.Where(o => o.Id != award.Id))
            {
                other.SubmitBankInfo(request.BankName, request.BankAccountNumber, request.BankAccountHolder, request.BankNote);
                awards.Update(other);
            }
        }

        await uow.SaveChangesAsync(ct);
        var race = await events.GetByIdWithDetailsAsync(award.EventId, ct);
        return PrizeMappings.ToDto(award, race?.Name ?? "Giải chạy");
    }
}

public sealed record ConfirmRunnerAwardReceivedCommand(
    Guid AwardId,
    string? Note = null) : IRequest<EventPrizeAwardDto>;

public sealed class ConfirmRunnerAwardReceivedCommandHandler(
    IRaceEventRepository events,
    IEventPrizeAwardRepository awards,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<ConfirmRunnerAwardReceivedCommand, EventPrizeAwardDto>
{
    public async Task<EventPrizeAwardDto> Handle(ConfirmRunnerAwardReceivedCommand request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var award = await awards.GetByIdAsync(request.AwardId, ct)
            ?? throw new DomainException("Không tìm thấy giải thưởng.");
        if (award.RunnerUserId != userId)
        {
            throw new DomainException("Bạn không phải người nhận giải thưởng này.");
        }

        award.ConfirmByRunner(request.Note);
        awards.Update(award);
        await uow.SaveChangesAsync(ct);

        var race = await events.GetByIdWithDetailsAsync(award.EventId, ct);
        return PrizeMappings.ToDto(award, race?.Name ?? "Giải chạy");
    }
}
