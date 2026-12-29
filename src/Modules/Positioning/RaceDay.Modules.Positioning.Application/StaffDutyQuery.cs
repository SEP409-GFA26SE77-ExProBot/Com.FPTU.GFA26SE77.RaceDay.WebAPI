using MediatR;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Positioning.Application;

public sealed class StaffDutyQuery(PositioningAccess access, IStaffCheckInStore store, TimeProvider clock) : IStaffDutyQuery
{
    public async Task<DateTimeOffset?> GetCheckedInAtAsync(Guid eventId, Guid userId, CancellationToken ct)
    {
        var race = await access.GetRaceAsync(eventId, ct);
        if (race is null || race.Status is "Cancelled" or "Completed" or "Suspended") return null;
        var reporting = await access.GetReportingAccessAsync(eventId, userId, ct);
        if (reporting is null || reporting.Assignments.Count == 0) return null;
        var at = await store.GetAsync(eventId, userId, ct);
        var now = clock.GetUtcNow();
        return at is { } value && value <= now && value.AddHours(24) > now ? value : null;
    }
}

public sealed record StaffDutyStatus(bool CheckedIn, DateTimeOffset? CheckedInAtUtc);
public sealed record GetMyStaffDutyQuery(Guid EventId, Guid UserId) : IRequest<StaffDutyStatus>;
public sealed class GetMyStaffDutyQueryHandler(IStaffDutyQuery duty) : IRequestHandler<GetMyStaffDutyQuery, StaffDutyStatus>
{
    public async Task<StaffDutyStatus> Handle(GetMyStaffDutyQuery request, CancellationToken ct)
    {
        var at = await duty.GetCheckedInAtAsync(request.EventId, request.UserId, ct);
        return new(at.HasValue, at);
    }
}
