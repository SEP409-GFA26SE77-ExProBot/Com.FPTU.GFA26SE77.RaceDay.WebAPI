using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

public sealed record ListPublicEventsQuery : IRequest<IReadOnlyList<RaceEventListItemDto>>;

public sealed class ListPublicEventsQueryHandler(IRaceEventRepository events)
    : IRequestHandler<ListPublicEventsQuery, IReadOnlyList<RaceEventListItemDto>>
{
    public async Task<IReadOnlyList<RaceEventListItemDto>> Handle(ListPublicEventsQuery request, CancellationToken cancellationToken)
    {
        var items = await events.ListPublicAsync(cancellationToken);
        return items.Select(RaceEventDtoMapper.ToListItem).ToList();
    }
}

/// <summary>
/// Danh sách giải để khám phá (trang chủ, /events): như public nhưng bỏ giải do chính người gọi tổ chức.
/// UserId lấy từ token; khách chưa đăng nhập thấy đủ danh sách public.
/// </summary>
public sealed record ListDiscoverableEventsQuery : IRequest<IReadOnlyList<RaceEventListItemDto>>;

public sealed class ListDiscoverableEventsQueryHandler(
    IRaceEventRepository events,
    RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor currentUser)
    : IRequestHandler<ListDiscoverableEventsQuery, IReadOnlyList<RaceEventListItemDto>>
{
    public async Task<IReadOnlyList<RaceEventListItemDto>> Handle(ListDiscoverableEventsQuery request, CancellationToken cancellationToken)
    {
        var items = await events.ListDiscoverableAsync(currentUser.UserId, cancellationToken);
        return items.Select(RaceEventDtoMapper.ToListItem).ToList();
    }
}

public sealed record GetRaceEventByIdQuery(Guid EventId) : IRequest<RaceEventDto>;

public sealed class GetRaceEventByIdQueryHandler(
    IRaceEventRepository events,
    IEventPrizeRepository prizes,
    RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor currentUser)
    : IRequestHandler<GetRaceEventByIdQuery, RaceEventDto>
{
    private static readonly HashSet<RaceEventStatus> PublicStatuses =
    [
        RaceEventStatus.Approved,
        RaceEventStatus.RegistrationOpen,
        RaceEventStatus.Closed,
        RaceEventStatus.InProgress,
        RaceEventStatus.Completed
    ];

    public async Task<RaceEventDto> Handle(GetRaceEventByIdQuery request, CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        RaceEventAccessPolicy.EnsureCanView(race, currentUser, PublicStatuses);

        var eventPrizes = await prizes.ListByEventAsync(race.Id, cancellationToken);
        return RaceEventDtoMapper.ToDetail(race, eventPrizes);
    }
}

/// <summary>Public/filter (leaderboard): id + tên + km + type chip — không giá, không giờ XP.</summary>
public sealed record RaceEventDistanceDto(Guid Id, string Name, double DistanceKm, string Type);

public sealed record GetRaceEventDistancesByIdQuery(Guid EventId)
    : IRequest<IReadOnlyList<RaceEventDistanceDto>>;

public sealed class GetRaceEventDistancesByIdQueryHandler(
    IRaceEventRepository events,
    RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor currentUser)
    : IRequestHandler<GetRaceEventDistancesByIdQuery, IReadOnlyList<RaceEventDistanceDto>>
{
    private static readonly HashSet<RaceEventStatus> PublicStatuses =
    [
        RaceEventStatus.Approved,
        RaceEventStatus.RegistrationOpen,
        RaceEventStatus.Closed,
        RaceEventStatus.InProgress,
        RaceEventStatus.Completed
    ];

    public async Task<IReadOnlyList<RaceEventDistanceDto>> Handle(
        GetRaceEventDistancesByIdQuery request,
        CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        RaceEventAccessPolicy.EnsureCanView(race, currentUser, PublicStatuses);

        return race.Distances
            .OrderBy(d => d.DistanceKm)
            .Select(d => new RaceEventDistanceDto(
                d.Id,
                string.IsNullOrWhiteSpace(d.Name) ? d.Type : d.Name,
                d.DistanceKm,
                DistanceLeaderboardTypes.Normalize(d.Type, d.DistanceKm)))
            .ToList();
    }
}

public sealed record ListPendingEventsQuery : IRequest<IReadOnlyList<RaceEventDto>>;

public sealed class ListPendingEventsQueryHandler(IRaceEventRepository events)
    : IRequestHandler<ListPendingEventsQuery, IReadOnlyList<RaceEventDto>>
{
    public async Task<IReadOnlyList<RaceEventDto>> Handle(ListPendingEventsQuery request, CancellationToken cancellationToken)
    {
        var items = await events.ListByStatusAsync(RaceEventStatus.PendingApproval, cancellationToken);
        return items.Select(RaceEventDtoMapper.ToDetail).ToList();
    }
}

public sealed record ListOrganizerEventsQuery : IRequest<IReadOnlyList<RaceEventListItemDto>>;

public sealed class ListOrganizerEventsQueryHandler(
    IRaceEventRepository events,
    RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor currentUser)
    : IRequestHandler<ListOrganizerEventsQuery, IReadOnlyList<RaceEventListItemDto>>
{
    public async Task<IReadOnlyList<RaceEventListItemDto>> Handle(ListOrganizerEventsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var items = await events.ListByOrganizerAsync(userId, cancellationToken);
        return items.Select(RaceEventDtoMapper.ToListItem).ToList();
    }
}

internal static class RaceEventAccessPolicy
{
    public static void EnsureCanView(
        RaceEvent race,
        RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor currentUser,
        IReadOnlySet<RaceEventStatus> publicStatuses)
    {
        if (publicStatuses.Contains(race.Status))
        {
            return;
        }

        var userId = currentUser.UserId;
        // Manager duyệt giải cần xem Pending/Draft/Rejected; Admin tương tự.
        if (userId is null
            || (race.OrganizerUserId != userId
                && !currentUser.IsAdmin
                && !currentUser.IsManager))
        {
            throw new DomainException("Không tìm thấy giải.");
        }
    }
}
