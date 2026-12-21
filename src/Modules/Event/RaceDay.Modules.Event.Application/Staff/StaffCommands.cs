using RaceDay.Modules.Map.Contracts.Courses;
using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Application.Users.Queries;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Staff;

public sealed record StaffStationItemDto(string StationId, string? StationLabel);

/// <summary>Một phân công trong giải. Tên, email, SĐT lấy từ hồ sơ nhân sự của Organizer.</summary>
public sealed record EventStaffMemberDto(
    Guid Id,
    Guid EventId,
    string Role,
    string FullName,
    string Email,
    string? Phone,
    string Status,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto> Stations,
    DateTime CreatedAt,
    Guid? UserId,
    bool AccountLocked,
    string? Username = null,
    Guid? OrganizerStaffId = null,
    Guid? DistanceId = null);

/// <summary>
/// Phân công hồ sơ có sẵn vào giải, kèm cự ly và (tuỳ chọn) vị trí. Stations[0] là vị trí chính,
/// các phần tử sau là vị trí phụ của Photographer (checkpoint cùng cự ly).
/// </summary>
public sealed record AssignEventStaffRequest(
    Guid OrganizerStaffId,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null,
    Guid? DistanceId = null);

public sealed record AssignEventStaffStationRequest(
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null,
    Guid? DistanceId = null);

public sealed record ListEventStaffQuery(Guid EventId, string? Role) : IRequest<IReadOnlyList<EventStaffMemberDto>>;
public sealed record ListManagerEventStaffQuery(Guid EventId, string? Role = null) : IRequest<IReadOnlyList<EventStaffMemberDto>>;
public sealed record AssignEventStaffCommand(Guid EventId, AssignEventStaffRequest Body) : IRequest<EventStaffMemberDto>;
public sealed record AssignEventStaffStationCommand(Guid EventId, Guid MemberId, AssignEventStaffStationRequest Body)
    : IRequest<EventStaffMemberDto>;
public sealed record RevokeEventStaffCommand(Guid EventId, Guid MemberId) : IRequest;
public sealed record GetEventStaffLockQuery(Guid EventId) : IRequest<EventStaffLockDto>;

internal static class EventStaffMapper
{
    public static EventStaffMemberDto ToDto(
        EventStaffMember m,
        OrganizerStaff? profile,
        bool accountLocked = false,
        string? username = null)
    {
        var stations = m.GetStations()
            .Select(s => new StaffStationItemDto(s.StationId, s.StationLabel))
            .ToList();
        return new(
            m.Id,
            m.EventId,
            ToRoleApi(m.Role),
            profile?.FullName ?? string.Empty,
            profile?.Email ?? string.Empty,
            profile?.Phone,
            ToStatusApi(m.Status),
            m.StationId,
            m.StationLabel,
            stations,
            m.CreatedAtUtc,
            m.UserId,
            accountLocked,
            username,
            m.OrganizerStaffId,
            m.DistanceId);
    }

    public static IReadOnlyList<StaffStationAssignment> ResolveStations(
        IReadOnlyList<StaffStationItemDto>? stations,
        string? stationId,
        string? stationLabel)
    {
        if (stations is { Count: > 0 })
        {
            return stations
                .Where(s => !string.IsNullOrWhiteSpace(s.StationId))
                .Select(s => new StaffStationAssignment(s.StationId.Trim(), s.StationLabel))
                .ToList();
        }

        if (string.IsNullOrWhiteSpace(stationId))
        {
            return [];
        }

        return [new StaffStationAssignment(stationId.Trim(), stationLabel)];
    }

    public static EventStaffRole ParseRole(string? role) => (role ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "race-staff" or "racestaff" or "race_staff"
            or "coordinator" or "volunteer" => EventStaffRole.RaceStaff,
        "photographer" => EventStaffRole.Photographer,
        _ => throw new DomainException("Role nhân sự không hợp lệ (race-staff|photographer).")
    };

    public static string ToRoleApi(EventStaffRole role) => role switch
    {
        EventStaffRole.RaceStaff => "race-staff",
        EventStaffRole.Photographer => "photographer",
        _ => role.ToString().ToLowerInvariant()
    };

    public static string ToStatusApi(EventStaffStatus status) => status switch
    {
        EventStaffStatus.Invited => "invited",
        EventStaffStatus.Active => "active",
        EventStaffStatus.Revoked => "revoked",
        _ => status.ToString().ToLowerInvariant()
    };

    public static async Task<IReadOnlyDictionary<Guid, UserAccessSummaryDto>> SummariesAsync(
        IMediator mediator,
        IEnumerable<Guid?> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds
            .Where(id => id is { } value && value != Guid.Empty)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, UserAccessSummaryDto>();
        }

        return await mediator.Send(new GetUsersAccessSummaryQuery(ids), cancellationToken)
               ?? new Dictionary<Guid, UserAccessSummaryDto>();
    }

    public static async Task<EventStaffMemberDto> ToDtoWithLockAsync(
        EventStaffMember m,
        OrganizerStaff? profile,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var summaries = await SummariesAsync(mediator, [m.UserId], cancellationToken);
        return m.UserId is { } uid && summaries.TryGetValue(uid, out var summary)
            ? ToDto(m, profile, summary.IsLocked, summary.Username)
            : ToDto(m, profile);
    }
}

public sealed class ListEventStaffQueryHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IOrganizerStaffRepository profiles,
    IMediator mediator,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<ListEventStaffQuery, IReadOnlyList<EventStaffMemberDto>>,
      IRequestHandler<ListManagerEventStaffQuery, IReadOnlyList<EventStaffMemberDto>>
{
    public async Task<IReadOnlyList<EventStaffMemberDto>> Handle(ListEventStaffQuery request, CancellationToken cancellationToken)
    {
        await EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        return await ListInternalAsync(request.EventId, request.Role, cancellationToken);
    }

    public async Task<IReadOnlyList<EventStaffMemberDto>> Handle(ListManagerEventStaffQuery request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAdmin && !currentUser.IsManager)
        {
            await EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        }
        else if (await events.GetByIdAsync(request.EventId, cancellationToken) is null)
        {
            throw new DomainException("Không tìm thấy giải.");
        }
        return await ListInternalAsync(request.EventId, request.Role, cancellationToken);
    }

    private async Task<IReadOnlyList<EventStaffMemberDto>> ListInternalAsync(
        Guid eventId,
        string? rawRole,
        CancellationToken cancellationToken)
    {
        EventStaffRole? role = null;
        if (!string.IsNullOrWhiteSpace(rawRole))
        {
            role = EventStaffMapper.ParseRole(rawRole);
        }

        var list = await staff.ListByEventAsync(eventId, role, cancellationToken);
        var profileById = (await profiles.ListByIdsAsync(
                list.Select(m => m.OrganizerStaffId).ToArray(), cancellationToken))
            .ToDictionary(p => p.Id);
        var summaries = await EventStaffMapper.SummariesAsync(mediator, list.Select(m => m.UserId), cancellationToken);

        return list.Select(m =>
            {
                var profile = profileById.GetValueOrDefault(m.OrganizerStaffId);
                return m.UserId is { } uid && summaries.TryGetValue(uid, out var summary)
                    ? EventStaffMapper.ToDto(m, profile, summary.IsLocked, summary.Username)
                    : EventStaffMapper.ToDto(m, profile);
            })
            .ToList();
    }

    internal static async Task<RaceEvent> EnsureOrganizerAsync(
        IRaceEventRepository events,
        ICurrentUserAccessor currentUser,
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        return race;
    }
}

public sealed class AssignEventStaffCommandValidator : AbstractValidator<AssignEventStaffCommand>
{
    public AssignEventStaffCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Body).NotNull();
        RuleFor(x => x.Body.OrganizerStaffId).NotEmpty().WithMessage("Chọn nhân sự cần phân công.");
    }
}

/// <summary>
/// Phân công một hồ sơ nhân sự có sẵn vào giải: hồ sơ thuộc Organizer của giải, chưa có trong giải,
/// không trùng lịch với giải khác, vị trí hợp vai trò. Gửi email phân công sau khi lưu.
/// </summary>
public sealed class AssignEventStaffCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IOrganizerStaffRepository profiles,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    StaffNotifier notifier) : IRequestHandler<AssignEventStaffCommand, EventStaffMemberDto>
{
    public async Task<EventStaffMemberDto> Handle(AssignEventStaffCommand request, CancellationToken cancellationToken)
    {
        var race = await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        await StaffEditLock.EnsureNotStartedAsync(events, race, DateTime.UtcNow, cancellationToken);
        var profile = await profiles.GetByIdAsync(request.Body.OrganizerStaffId, cancellationToken);
        if (profile is null || profile.OrganizerUserId != race.OrganizerUserId)
        {
            throw new DomainException("Không tìm thấy nhân sự trong danh sách của ban tổ chức.");
        }

        if (profile.IsRemoved)
        {
            throw new DomainException("Nhân sự đã bị xoá khỏi danh sách. Hãy khôi phục trước khi phân công.", StaffErrorCodes.Removed);
        }

        if (await staff.GetOpenAssignmentAsync(race.Id, profile.Id, cancellationToken) is not null)
        {
            throw new DomainException("Nhân sự đã có trong giải này.", StaffErrorCodes.AlreadyInEvent);
        }

        var conflicts = await staff.ListScheduleConflictsAsync(
            profile.Id,
            race.Id,
            race.EventDate,
            StaffSchedule.LastDay(race.EventDate, race.EndDate),
            cancellationToken);
        if (conflicts.Count > 0)
        {
            throw new DomainException(StaffScheduleText.Conflict(conflicts[0]), StaffErrorCodes.ScheduleConflict);
        }

        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        await StaffStationValidation.EnsureEventDistanceAsync(events, race.Id, request.Body.DistanceId, cancellationToken);
        await StaffStationValidation.ValidateAsync(courses, race.Id, profile.Role, stations, cancellationToken);

        var member = EventStaffMember.Assign(race.Id, profile, stations, request.Body.DistanceId);
        await staff.AddAsync(member, cancellationToken);
        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (StaffDbErrors.IsUniqueViolation(ex))
        {
            throw new StaffConflictException("Nhân sự vừa được phân công vào giải này. Vui lòng tải lại.", StaffErrorCodes.AlreadyInEvent);
        }

        await notifier.SendAssignedAsync(profile, race, member, cancellationToken);
        return await EventStaffMapper.ToDtoWithLockAsync(member, profile, mediator, cancellationToken);
    }
}

public sealed class AssignEventStaffStationCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IOrganizerStaffRepository profiles,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    StaffNotifier notifier) : IRequestHandler<AssignEventStaffStationCommand, EventStaffMemberDto>
{
    public async Task<EventStaffMemberDto> Handle(AssignEventStaffStationCommand request, CancellationToken cancellationToken)
    {
        var race = await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        await StaffEditLock.EnsureNotStartedAsync(events, race, DateTime.UtcNow, cancellationToken);
        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        await StaffStationValidation.EnsureEventDistanceAsync(events, request.EventId, request.Body.DistanceId, cancellationToken);
        await StaffStationValidation.ValidateAsync(courses, request.EventId, member.Role, stations, cancellationToken);
        var oldStationId = member.StationId;
        var oldStation = StaffNotifier.StationText(member.StationLabel, member.StationId);
        member.AssignStations(stations, request.Body.DistanceId);
        staff.Update(member);
        await uow.SaveChangesAsync(cancellationToken);

        var profile = await profiles.GetByIdAsync(member.OrganizerStaffId, cancellationToken);
        if (profile is not null
            && member.Status != EventStaffStatus.Revoked
            && !string.Equals(oldStationId, member.StationId, StringComparison.Ordinal))
        {
            await notifier.SendStationChangedAsync(
                profile,
                race,
                oldStation,
                StaffNotifier.StationText(member.StationLabel, member.StationId),
                cancellationToken);
        }

        return await EventStaffMapper.ToDtoWithLockAsync(member, profile, mediator, cancellationToken);
    }
}

/// <summary>Gỡ khỏi giải này; hồ sơ và tài khoản vẫn còn. Gửi email bị gỡ sau khi lưu.</summary>
public sealed class RevokeEventStaffCommandHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IOrganizerStaffRepository profiles,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser,
    StaffNotifier notifier) : IRequestHandler<RevokeEventStaffCommand>
{
    public async Task Handle(RevokeEventStaffCommand request, CancellationToken cancellationToken)
    {
        var race = await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        if (member.Status == EventStaffStatus.Revoked)
        {
            return;
        }

        await StaffEditLock.EnsureNotStartedAsync(events, race, DateTime.UtcNow, cancellationToken);
        member.Revoke();
        staff.Update(member);
        await uow.SaveChangesAsync(cancellationToken);

        var profile = await profiles.GetByIdAsync(member.OrganizerStaffId, cancellationToken);
        if (profile is not null)
        {
            await notifier.SendRemovedFromEventAsync(
                profile,
                race.Name,
                race.EventDate,
                race.EndDate,
                "Ban tổ chức đã gỡ bạn khỏi giải.",
                cancellationToken);
        }
    }
}

/// <summary>Giải đã bắt đầu thì khoá thay đổi nhân sự (UI dùng để tắt nút).</summary>
public sealed class GetEventStaffLockQueryHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetEventStaffLockQuery, EventStaffLockDto>
{
    public async Task<EventStaffLockDto> Handle(GetEventStaffLockQuery request, CancellationToken cancellationToken)
    {
        var race = await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        return await StaffEditLock.ForAsync(events, race, DateTime.UtcNow, cancellationToken);
    }
}

internal static class StaffScheduleText
{
    public static string Conflict(StaffScheduleConflict conflict)
        => $"Nhân sự đã được phân công giải {conflict.EventName} ({StaffNotifier.FormatDates(conflict.EventDate, conflict.EndDate)}), trùng ngày với giải này.";
}

internal static class StaffStationValidation
{
    /// <summary>Cự ly gửi lên phải thuộc giải.</summary>
    public static async Task EnsureEventDistanceAsync(
        IRaceEventRepository events, Guid eventId, Guid? distanceId, CancellationToken ct)
    {
        if (distanceId is not { } id || id == Guid.Empty)
        {
            return;
        }

        var race = await events.GetByIdWithDetailsAsync(eventId, ct);
        if (race is null || race.Distances.All(d => d.Id != id))
        {
            throw new DomainException("Cự ly không thuộc giải này.");
        }
    }

    public static async Task ValidateAsync(IRaceCourseReadQuery courses, Guid eventId, EventStaffRole role,
        IReadOnlyList<StaffStationAssignment> stations, CancellationToken ct)
    {
        var max = role == EventStaffRole.Photographer
            ? EventStaffMember.MaxPhotographerStations
            : EventStaffMember.MaxRaceStaffStations;
        if (stations.Count > max)
        {
            throw new DomainException(role == EventStaffRole.Photographer
                ? $"Photographer tối đa 1 vị trí chính và {max - 1} vị trí phụ."
                : "Mỗi nhân sự chỉ được gán 1 vị trí trong một giải.");
        }

        var coursesByDistance = new Dictionary<Guid, RaceCourseSnapshot?>();
        foreach (var station in stations)
        {
            var stationId = station.StationId;
            if (stationId.Length > 120) throw new DomainException("Mã vị trí quá dài.");
            if (stationId.StartsWith("duty:", StringComparison.Ordinal))
            {
                var valid = role switch
                {
                    EventStaffRole.RaceStaff => stationId == "duty:broom",
                    EventStaffRole.Photographer => stationId == "duty:float",
                    _ => false
                };
                if (!valid) throw new DomainException("Nhiệm vụ không phù hợp với vai trò nhân sự.");
                continue;
            }

            var parts = stationId.Split(':', 3);
            if (parts.Length != 3 || parts[0] != "map" || !Guid.TryParse(parts[1], out var distanceId))
            {
                throw new DomainException("Vị trí phải là checkpoint hoặc nhiệm vụ hợp lệ.");
            }
            if (!coursesByDistance.TryGetValue(distanceId, out var course))
            {
                course = await courses.GetAsync(eventId, distanceId, ct);
                coursesByDistance.Add(distanceId, course);
            }
            if (course?.Checkpoints.Any(checkpoint => checkpoint.Id == parts[2]
                && checkpoint.Type.Trim().ToLowerInvariant() is "start" or "cp" or "finish") != true)
            {
                throw new DomainException("Checkpoint không thuộc giải/cự ly hoặc không phù hợp vai trò.");
            }
        }
    }
}
