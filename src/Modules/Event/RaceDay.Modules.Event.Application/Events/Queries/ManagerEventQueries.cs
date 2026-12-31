using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

/// <summary>One row of the Manager event list (Manager suspends from here; Chi tiết opens the appeal page).</summary>
public sealed record ManagerEventListItemDto(
    Guid Id,
    string Name,
    string Location,
    string Date,
    string Status,
    string OrganizerName,
    string OrganizerEmail,
    int ActiveRunners,
    bool CanSuspend,
    /// <summary>Đình chỉ bởi Manager (có hồ sơ đình chỉ); false khi khoá do hết hạn gói hoặc không bị đình chỉ.</summary>
    bool SuspendedByManager,
    /// <summary>Số đơn kháng cáo của lần đình chỉ hiện tại. &gt; 0 thì hiện nút Chi tiết.</summary>
    int AppealCount,
    bool HasPendingAppeal);

public sealed record ManagerEventPageDto(
    IReadOnlyList<ManagerEventListItemDto> Items,
    int Total,
    int Page,
    int PageSize);

/// <param name="Status">API status ("registration-open", "suspended"…). Null/"all" = every status except draft.</param>
/// <param name="Search">Event name, location, organizer name or email.</param>
public sealed record ListManagerEventsQuery(string? Status, string? Search, int Page = 1, int PageSize = 20)
    : IRequest<ManagerEventPageDto>;

public sealed class ListManagerEventsQueryValidator : AbstractValidator<ListManagerEventsQuery>
{
    public ListManagerEventsQueryValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(200);
    }
}

public sealed class ListManagerEventsQueryHandler(IRaceEventRepository events, IEventSuspensionRepository suspensions)
    : IRequestHandler<ListManagerEventsQuery, ManagerEventPageDto>
{
    /// <summary>Statuses <see cref="RaceEvent.SuspendByManager"/> accepts.</summary>
    public static readonly IReadOnlySet<RaceEventStatus> Suspendable = new HashSet<RaceEventStatus>
    {
        RaceEventStatus.Approved, RaceEventStatus.RegistrationOpen, RaceEventStatus.Closed, RaceEventStatus.InProgress
    };

    public async Task<ManagerEventPageDto> Handle(ListManagerEventsQuery request, CancellationToken cancellationToken)
    {
        RaceEventStatus? status = null;
        var raw = request.Status?.Trim();
        if (!string.IsNullOrEmpty(raw) && !raw.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            status = Enum.GetValues<RaceEventStatus>()
                .Where(s => s != RaceEventStatus.Draft)
                .Cast<RaceEventStatus?>()
                .FirstOrDefault(s => RaceEventDtoMapper.ToApiStatus(s!.Value).Equals(raw, StringComparison.OrdinalIgnoreCase))
                ?? throw new DomainException("Trạng thái giải không hợp lệ.");
        }

        var (items, total) = await events.ListForManagerAsync(
            status, request.Search?.Trim(), request.Page, request.PageSize, cancellationToken);
        var appeals = await suspensions.GetActiveSummariesAsync(
            items.Where(e => e.Status == RaceEventStatus.Suspended).Select(e => e.Id).ToList(), cancellationToken);
        return new ManagerEventPageDto(
            items.Select(e => new ManagerEventListItemDto(
                e.Id,
                e.Name,
                e.Location,
                e.EventDate.ToString("yyyy-MM-dd"),
                RaceEventDtoMapper.ToApiStatus(e.Status),
                e.Organizer.Name,
                e.Organizer.Email,
                e.ActiveRunners,
                Suspendable.Contains(e.Status),
                appeals.ContainsKey(e.Id),
                appeals.TryGetValue(e.Id, out var a) ? a.AppealCount : 0,
                a?.HasPendingAppeal ?? false)).ToList(),
            total,
            request.Page,
            request.PageSize);
    }
}
