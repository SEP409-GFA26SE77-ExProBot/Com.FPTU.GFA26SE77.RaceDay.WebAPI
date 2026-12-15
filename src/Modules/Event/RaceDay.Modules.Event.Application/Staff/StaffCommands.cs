using RaceDay.Modules.Map.Contracts.Courses;
using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Staff;

public sealed record StaffStationItemDto(string StationId, string? StationLabel);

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
    string? Username = null);

public sealed record InviteEventStaffRequest(
    string Role,
    string? Email,
    string FullName,
    string? Phone,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null,
    string? Password = null);

public sealed record InviteEventStaffResult(
    EventStaffMemberDto Member,
    string? Username,
    string Password,
    bool PasswordSentByEmail);

public sealed record AddEventStaffRequest(
    string Role,
    string FullName,
    string? Email,
    string? Phone,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null);

public sealed record AssignEventStaffStationRequest(
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null);

public sealed record UpdateEventStaffRequest(
    string FullName,
    string? Email,
    string? Phone,
    string? StationId,
    string? StationLabel,
    IReadOnlyList<StaffStationItemDto>? Stations = null);

public sealed record ResetEventStaffPasswordResult(
    string Username,
    string Password,
    bool PasswordSentByEmail);

public sealed record SetEventStaffLockRequest(bool Locked);

public sealed record ListEventStaffQuery(Guid EventId, string? Role) : IRequest<IReadOnlyList<EventStaffMemberDto>>;
public sealed record ListManagerEventStaffQuery(Guid EventId, string? Role = null) : IRequest<IReadOnlyList<EventStaffMemberDto>>;
public sealed record InviteEventStaffCommand(Guid EventId, InviteEventStaffRequest Body) : IRequest<InviteEventStaffResult>;
public sealed record AddEventStaffCommand(Guid EventId, AddEventStaffRequest Body) : IRequest<EventStaffMemberDto>;
public sealed record UpdateEventStaffCommand(Guid EventId, Guid MemberId, UpdateEventStaffRequest Body)
    : IRequest<EventStaffMemberDto>;
public sealed record AssignEventStaffStationCommand(Guid EventId, Guid MemberId, AssignEventStaffStationRequest Body)
    : IRequest<EventStaffMemberDto>;
public sealed record ResetEventStaffPasswordCommand(Guid EventId, Guid MemberId) : IRequest<ResetEventStaffPasswordResult>;
public sealed record SetEventStaffLockCommand(Guid EventId, Guid MemberId, SetEventStaffLockRequest Body) : IRequest;
public sealed record RevokeEventStaffCommand(Guid EventId, Guid MemberId) : IRequest;

internal static class EventStaffMapper
{
    public static EventStaffMemberDto ToDto(
        EventStaffMember m,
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
            m.FullName,
            m.Email,
            m.Phone,
            ToStatusApi(m.Status),
            m.StationId,
            m.StationLabel,
            stations,
            m.CreatedAtUtc,
            m.UserId,
            accountLocked,
            username);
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

    public static async Task<EventStaffMemberDto> ToDtoWithLockAsync(
        EventStaffMember m,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var locked = false;
        string? username = null;
        if (m.UserId is { } uid)
        {
            var summaries = await mediator.Send(
                new RaceDay.Modules.Iam.Application.Users.Queries.GetUsersAccessSummaryQuery([uid]),
                cancellationToken);
            if (summaries is not null && summaries.TryGetValue(uid, out var summary))
            {
                locked = summary.IsLocked;
                username = summary.Username;
            }
            else
            {
                locked = await mediator.Send(
                    new RaceDay.Modules.Iam.Application.Users.Queries.IsUserLockedQuery(uid),
                    cancellationToken);
            }
        }

        return ToDto(m, locked, username);
    }
}

public sealed class InviteEventStaffCommandValidator : AbstractValidator<InviteEventStaffCommand>
{
    public InviteEventStaffCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Body).NotNull();
        RuleFor(x => x.Body.FullName).NotEmpty().MaximumLength(100);
        // Email liên hệ là tuỳ chọn — chỉ validate format khi có giá trị.
        RuleFor(x => x.Body.Email)
            .Cascade(CascadeMode.Stop)
            .Must(e => string.IsNullOrWhiteSpace(e) || IsEmail(e!))
            .WithMessage("Email không hợp lệ.")
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Email));
        RuleFor(x => x.Body.Password)
            .MinimumLength(8)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Password));
        RuleFor(x => x.Body.Role).NotEmpty();
    }

    private static bool IsEmail(string value)
        => new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(value);
}

public sealed class AddEventStaffCommandValidator : AbstractValidator<AddEventStaffCommand>
{
    public AddEventStaffCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Body.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Body.Role).NotEmpty();
    }
}

public sealed class ListEventStaffQueryHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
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
        var userIds = list
            .Where(m => m.UserId is { } uid && uid != Guid.Empty)
            .Select(m => m.UserId!.Value)
            .Distinct()
            .ToArray();

        IReadOnlyDictionary<Guid, RaceDay.Modules.Iam.Application.Users.Queries.UserAccessSummaryDto> summaries =
            userIds.Length > 0
                ? await mediator.Send(
                    new RaceDay.Modules.Iam.Application.Users.Queries.GetUsersAccessSummaryQuery(userIds),
                    cancellationToken)
                  ?? new Dictionary<Guid, RaceDay.Modules.Iam.Application.Users.Queries.UserAccessSummaryDto>()
                : new Dictionary<Guid, RaceDay.Modules.Iam.Application.Users.Queries.UserAccessSummaryDto>();

        var result = new List<EventStaffMemberDto>(list.Count);
        foreach (var m in list)
        {
            if (m.UserId is { } uid && summaries.TryGetValue(uid, out var summary))
            {
                result.Add(EventStaffMapper.ToDto(m, summary.IsLocked, summary.Username));
            }
            else if (m.UserId is { } fallbackUid)
            {
                var locked = await mediator.Send(
                    new RaceDay.Modules.Iam.Application.Users.Queries.IsUserLockedQuery(fallbackUid),
                    cancellationToken);
                result.Add(EventStaffMapper.ToDto(m, locked));
            }
            else
            {
                result.Add(EventStaffMapper.ToDto(m));
            }
        }

        return result;
    }

    internal static async Task EnsureOrganizerAsync(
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
    }
}

public sealed class InviteEventStaffCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser,
    IMediator mediator) : IRequestHandler<InviteEventStaffCommand, InviteEventStaffResult>
{
    public async Task<InviteEventStaffResult> Handle(InviteEventStaffCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var role = EventStaffMapper.ParseRole(request.Body.Role);
        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        await StaffStationValidation.ValidateAsync(courses, request.EventId, role, stations, cancellationToken);
        var email = string.IsNullOrWhiteSpace(request.Body.Email)
            ? null
            : request.Body.Email.Trim().ToLowerInvariant();
        if (email is not null
            && await staff.ExistsActiveEmailRoleAsync(
                request.EventId, role, email, cancellationToken: cancellationToken))
        {
            throw new DomainException("Email đã có trong danh sách role này.");
        }

        var race = await events.GetByIdAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var iamRole = role switch
        {
            EventStaffRole.RaceStaff => "Race-staff",
            EventStaffRole.Photographer => "Photographer",
            _ => throw new DomainException("Role nhân sự không hợp lệ.")
        };

        var member = EventStaffMember.Invite(request.EventId, role, email, request.Body.FullName,
            request.Body.Phone, stationId: null, stationLabel: null);
        member.AssignStations(stations);

        // NotifyEmail = hộp thư nhận SMTP (tuỳ chọn); IAM email/username được gen
        var provisioned = await mediator.Send(
            new RaceDay.Modules.Iam.Application.Users.ProvisionStaff.ProvisionStaffAccountCommand(
                email,
                request.Body.FullName,
                iamRole,
                request.Body.Phone,
                race.Name,
                member.StationLabel,
                request.Body.Password),
            cancellationToken);

        member.LinkUser(provisioned.UserId);
        await staff.AddAsync(member, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return new InviteEventStaffResult(
            EventStaffMapper.ToDto(member, accountLocked: false, provisioned.Username),
            provisioned.Username,
            provisioned.PlainPassword,
            provisioned.PasswordSentByEmail);
    }
}

public sealed class AddEventStaffCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<AddEventStaffCommand, EventStaffMemberDto>
{
    public async Task<EventStaffMemberDto> Handle(AddEventStaffCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var role = EventStaffMapper.ParseRole(request.Body.Role);
        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        await StaffStationValidation.ValidateAsync(courses, request.EventId, role, stations, cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.Body.Email))
        {
            var email = request.Body.Email.Trim().ToLowerInvariant();
            if (await staff.ExistsActiveEmailRoleAsync(
                    request.EventId, role, email, cancellationToken: cancellationToken))
            {
                throw new DomainException("Email đã có trong danh sách role này.");
            }
        }

        var member = EventStaffMember.AddDirect(
            request.EventId,
            role,
            request.Body.FullName,
            request.Body.Email,
            request.Body.Phone,
            stationId: null,
            stationLabel: null);
        member.AssignStations(stations);
        await staff.AddAsync(member, cancellationToken);
        await uow.SaveChangesAsync(cancellationToken);
        return EventStaffMapper.ToDto(member);
    }
}

public sealed class UpdateEventStaffCommandValidator : AbstractValidator<UpdateEventStaffCommand>
{
    public UpdateEventStaffCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.MemberId).NotEmpty();
        RuleFor(x => x.Body.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Body.Email)
            .EmailAddress()
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Email));
    }
}

public sealed class UpdateEventStaffCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<UpdateEventStaffCommand, EventStaffMemberDto>
{
    public async Task<EventStaffMemberDto> Handle(UpdateEventStaffCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        var nextEmail = request.Body.Email?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(nextEmail)
            && !string.Equals(nextEmail, member.Email, StringComparison.OrdinalIgnoreCase)
            && await staff.ExistsActiveEmailRoleAsync(
                request.EventId,
                member.Role,
                nextEmail,
                excludeMemberId: request.MemberId,
                cancellationToken: cancellationToken))
        {
            throw new DomainException("Email đã có trong danh sách role này.");
        }

        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        var stationIdsChanged = !stations.Select(station => station.StationId)
            .SequenceEqual(member.GetStations().Select(station => station.StationId));
        if (stationIdsChanged)
        {
            await StaffStationValidation.ValidateAsync(courses, request.EventId, member.Role, stations, cancellationToken);
        }

        member.UpdateProfile(request.Body.FullName, request.Body.Phone, request.Body.Email);
        if (stationIdsChanged)
        {
            member.AssignStations(stations);
        }
        staff.Update(member);
        await uow.SaveChangesAsync(cancellationToken);
        return await EventStaffMapper.ToDtoWithLockAsync(member, mediator, cancellationToken);
    }
}

public sealed class AssignEventStaffStationCommandHandler(
    IRaceCourseReadQuery courses,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<AssignEventStaffStationCommand, EventStaffMemberDto>
{
    public async Task<EventStaffMemberDto> Handle(AssignEventStaffStationCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        var stations = EventStaffMapper.ResolveStations(request.Body.Stations, request.Body.StationId, request.Body.StationLabel);
        await StaffStationValidation.ValidateAsync(courses, request.EventId, member.Role, stations, cancellationToken);
        member.AssignStations(stations);
        staff.Update(member);
        await uow.SaveChangesAsync(cancellationToken);
        return await EventStaffMapper.ToDtoWithLockAsync(member, mediator, cancellationToken);
    }
}

public sealed class ResetEventStaffPasswordCommandHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IMediator mediator) : IRequestHandler<ResetEventStaffPasswordCommand, ResetEventStaffPasswordResult>
{
    public async Task<ResetEventStaffPasswordResult> Handle(
        ResetEventStaffPasswordCommand request,
        CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        if (member.UserId is not { } userId)
        {
            throw new DomainException("Nhân sự chưa có tài khoản đăng nhập.");
        }

        var race = await events.GetByIdAsync(request.EventId, cancellationToken);
        var notify = member.Email.EndsWith("@staff.raceday.local", StringComparison.OrdinalIgnoreCase)
            ? null
            : member.Email;
        var reset = await mediator.Send(
            new RaceDay.Modules.Iam.Application.Users.ProvisionStaff.ResetStaffCredentialsCommand(
                userId,
                notify,
                member.FullName,
                race?.Name),
            cancellationToken);
        return new ResetEventStaffPasswordResult(
            reset.Username,
            reset.PlainPassword,
            reset.PasswordSentByEmail);
    }
}

public sealed class SetEventStaffLockCommandHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IMediator mediator) : IRequestHandler<SetEventStaffLockCommand>
{
    public async Task Handle(SetEventStaffLockCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        if (member.UserId is not { } userId)
        {
            throw new DomainException("Nhân sự chưa có tài khoản đăng nhập.");
        }

        if (request.Body.Locked)
        {
            await mediator.Send(new RaceDay.Modules.Iam.Application.Users.LockUser.LockUserCommand(userId), cancellationToken);
        }
        else
        {
            await mediator.Send(new RaceDay.Modules.Iam.Application.Users.UnlockUser.UnlockUserCommand(userId), cancellationToken);
        }
    }
}

public sealed class RevokeEventStaffCommandHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    ICurrentUserAccessor currentUser) : IRequestHandler<RevokeEventStaffCommand>
{
    public async Task Handle(RevokeEventStaffCommand request, CancellationToken cancellationToken)
    {
        await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, request.EventId, cancellationToken);
        var member = await staff.GetByIdAsync(request.MemberId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhân sự.");
        if (member.EventId != request.EventId)
        {
            throw new DomainException("Nhân sự không thuộc giải này.");
        }

        member.Revoke();
        staff.Update(member);
        await uow.SaveChangesAsync(cancellationToken);
    }
}

internal static class StaffStationValidation
{
    public static async Task ValidateAsync(IRaceCourseReadQuery courses, Guid eventId, EventStaffRole role,
        IReadOnlyList<StaffStationAssignment> stations, CancellationToken ct)
    {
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
