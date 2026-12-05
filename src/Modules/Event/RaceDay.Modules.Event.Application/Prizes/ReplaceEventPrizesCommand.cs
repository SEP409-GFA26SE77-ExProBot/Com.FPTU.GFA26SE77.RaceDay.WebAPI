using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

public sealed record EventPrizeInput(
    Guid DistanceId,
    string Gender,
    int Rank,
    string? Title,
    decimal Amount,
    string? Reward);

/// <summary>BTC thay toàn bộ giải thưởng của giải. Chỉ khi giải ở trạng thái nháp hoặc bị từ chối.</summary>
public sealed record ReplaceEventPrizesCommand(Guid EventId, IReadOnlyList<EventPrizeInput> Prizes)
    : IRequest<IReadOnlyList<EventPrizeDto>>;

public sealed class ReplaceEventPrizesCommandValidator : AbstractValidator<ReplaceEventPrizesCommand>
{
    public const int MaxPrizes = 500;

    public ReplaceEventPrizesCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Prizes).NotNull();
        RuleFor(x => x.Prizes.Count).LessThanOrEqualTo(MaxPrizes)
            .When(x => x.Prizes is not null)
            .WithMessage($"Tối đa {MaxPrizes} dòng giải thưởng.");
        RuleForEach(x => x.Prizes).ChildRules(p =>
        {
            p.RuleFor(x => x.DistanceId).NotEmpty();
            p.RuleFor(x => x.Rank).InclusiveBetween(1, EventPrize.MaxRank);
            p.RuleFor(x => x.Title).MaximumLength(EventPrize.MaxTitleLength);
            p.RuleFor(x => x.Amount).InclusiveBetween(0, EventPrize.MaxAmount);
            p.RuleFor(x => x.Reward).MaximumLength(EventPrize.MaxRewardLength);
        });
    }
}

public sealed class ReplaceEventPrizesCommandHandler(
    IRaceEventRepository events,
    IEventPrizeRepository prizes,
    ICurrentUserAccessor currentUser,
    IEventBus eventBus,
    TimeProvider clock) : IRequestHandler<ReplaceEventPrizesCommand, IReadOnlyList<EventPrizeDto>>
{
    public async Task<IReadOnlyList<EventPrizeDto>> Handle(ReplaceEventPrizesCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var items = request.Prizes
            .Select(p => EventPrize.Create(
                race.Id, p.DistanceId, PrizeApi.ParseGender(p.Gender), p.Rank, p.Title, p.Amount, p.Reward, now))
            .ToList();
        race.AssertCanReplacePrizes(items);

        await prizes.ReplaceForEventAsync(race.Id, items, cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.PrizesUpdated, userId, "RaceEvent", race.Id,
            new { count = items.Count }, cancellationToken);

        var saved = await prizes.ListByEventAsync(race.Id, cancellationToken);
        return saved.Select(PrizeApi.ToDto).ToList();
    }
}
