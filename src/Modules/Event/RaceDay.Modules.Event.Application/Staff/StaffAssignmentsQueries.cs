using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Staff;

public sealed record StaffAssignmentDto(
    Guid EventId,
    string EventName,
    string Role,
    string Status,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto> Stations,
    DateOnly? EventDate,
    DateOnly? EndDate = null,
    TimeOnly? StartTime = null,
    string Phase = StaffAssignmentPhase.Upcoming,
    Guid? DistanceId = null);

/// <summary>
/// Giai đoạn của giải so với hôm nay (giờ Việt Nam): ongoing (đang diễn ra), upcoming (sắp tới),
/// past (đã kết thúc hoặc đã huỷ). /staff/me trả theo thứ tự ongoing → upcoming → past.
/// </summary>
public static class StaffAssignmentPhase
{
    public const string Ongoing = "ongoing";
    public const string Upcoming = "upcoming";
    public const string Past = "past";

    public static string Of(DateOnly eventDate, DateOnly? endDate, RaceEventStatus status, DateOnly todayVietnam)
    {
        if (status == RaceEventStatus.Cancelled || !StaffSchedule.NotEnded(eventDate, endDate, todayVietnam))
        {
            return Past;
        }

        return eventDate <= todayVietnam ? Ongoing : Upcoming;
    }

    /// <summary>
    /// Đang diễn ra trước (ngày bắt đầu sớm trước), rồi sắp tới (gần nhất trước), rồi đã qua (mới nhất trước).
    /// Vì nhân sự không nhận hai giải trùng ngày, "giải hôm nay" luôn là phần tử đầu tiên nếu có.
    /// </summary>
    public static IReadOnlyList<StaffAssignmentDto> Sort(IEnumerable<StaffAssignmentDto> items)
        => items
            .OrderBy(x => Rank(x.Phase))
            .ThenBy(x => x.Phase == Past ? 0 : x.EventDate?.DayNumber ?? int.MaxValue)
            .ThenByDescending(x => x.Phase == Past
                ? StaffSchedule.LastDay(x.EventDate ?? DateOnly.MinValue, x.EndDate).DayNumber
                : 0)
            .ThenBy(x => x.EventName, StringComparer.CurrentCulture)
            .ToList();

    private static int Rank(string phase) => phase switch
    {
        Ongoing => 0,
        Upcoming => 1,
        _ => 2
    };
}

public sealed record ListMyStaffAssignmentsQuery : IRequest<IReadOnlyList<StaffAssignmentDto>>;

public sealed class ListMyStaffAssignmentsQueryHandler(
    IEventStaffMemberRepository staff,
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListMyStaffAssignmentsQuery, IReadOnlyList<StaffAssignmentDto>>
{
    public async Task<IReadOnlyList<StaffAssignmentDto>> Handle(
        ListMyStaffAssignmentsQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var members = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
        if (members.Count == 0)
        {
            return [];
        }

        var today = RaceLocalTime.Today(DateTime.UtcNow);
        var result = new List<StaffAssignmentDto>(members.Count);
        foreach (var m in members)
        {
            var race = await events.GetByIdAsync(m.EventId, cancellationToken);
            if (race is null)
            {
                continue;
            }

            result.Add(new StaffAssignmentDto(
                m.EventId,
                race.Name,
                EventStaffMapper.ToRoleApi(m.Role),
                EventStaffMapper.ToStatusApi(m.Status),
                m.StationId,
                m.StationLabel,
                m.GetStations()
                    .Select(s => new StaffStationItemDto(s.StationId, s.StationLabel))
                    .ToList(),
                race.EventDate,
                race.EndDate,
                race.StartTime,
                StaffAssignmentPhase.Of(race.EventDate, race.EndDate, race.Status, today),
                m.DistanceId));
        }

        return StaffAssignmentPhase.Sort(result);
    }
}
