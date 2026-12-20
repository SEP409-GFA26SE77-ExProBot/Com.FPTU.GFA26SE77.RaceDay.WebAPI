using MediatR;
using RaceDay.Modules.Event.Contracts.Events;

namespace RaceDay.Modules.Positioning.Application;

/// <summary>Một nhân sự đang check-in QR của giải. Ai không có trong danh sách là chưa check-in.</summary>
public sealed record StaffCheckInStatusDto(Guid UserId, DateTimeOffset CheckedInAtUtc);

/// <summary>Organizer only (tab «Check-in nhân sự»). Returns null when the caller is not the event's organizer.</summary>
public sealed record ListStaffCheckInsQuery(Guid EventId, Guid UserId) : IRequest<IReadOnlyList<StaffCheckInStatusDto>?>;

public sealed class ListStaffCheckInsQueryHandler(
    IEventOrganizerAccessQuery organizers,
    IEventPositioningAccessQuery staff,
    IStaffCheckInStore checkIns) : IRequestHandler<ListStaffCheckInsQuery, IReadOnlyList<StaffCheckInStatusDto>?>
{
    public async Task<IReadOnlyList<StaffCheckInStatusDto>?> Handle(
        ListStaffCheckInsQuery request,
        CancellationToken cancellationToken)
    {
        var race = await organizers.GetAsync(request.EventId, cancellationToken);
        if (race is null || race.OrganizerUserId != request.UserId) return null;

        // Chỉ nhân sự đang được phân công (Active) mới check-in được.
        var userIds = (await staff.ListActiveAsync(request.EventId, null, cancellationToken))
            .Select(a => a.UserId)
            .Distinct()
            .ToList();
        var result = new List<StaffCheckInStatusDto>(userIds.Count);
        foreach (var userId in userIds)
        {
            var at = await checkIns.GetAsync(request.EventId, userId, cancellationToken);
            if (at is { } checkedInAt) result.Add(new StaffCheckInStatusDto(userId, checkedInAt));
        }

        return result;
    }
}
