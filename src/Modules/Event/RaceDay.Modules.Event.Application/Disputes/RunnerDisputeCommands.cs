using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Application.Disputes;

public sealed record ListRecentJoinedEventsQuery(int Page = 1, int PageSize = 20)
    : IRequest<RunnerPageDto<RecentJoinedEventDto>>;

public sealed class ListRecentJoinedEventsQueryValidator : AbstractValidator<ListRecentJoinedEventsQuery>
{
    public ListRecentJoinedEventsQueryValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 1_000_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class ListRecentJoinedEventsQueryHandler(
    IRecentJoinedEventQuery recentEvents,
    ICurrentUserAccessor currentUser,
    TimeProvider timeProvider) : IRequestHandler<ListRecentJoinedEventsQuery, RunnerPageDto<RecentJoinedEventDto>>
{
    public Task<RunnerPageDto<RecentJoinedEventDto>> Handle(ListRecentJoinedEventsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var today = RaceLocalTime.Today(timeProvider.GetUtcNow().UtcDateTime);
        return recentEvents.ListAsync(userId, today, request.Page, request.PageSize, cancellationToken);
    }
}
