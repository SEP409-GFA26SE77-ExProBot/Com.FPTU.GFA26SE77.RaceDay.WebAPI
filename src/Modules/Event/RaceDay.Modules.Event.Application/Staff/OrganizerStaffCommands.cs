using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Application.Users.LockUser;
using RaceDay.Modules.Iam.Application.Users.ProvisionStaff;
using RaceDay.Modules.Iam.Application.Users.Queries;
using RaceDay.Modules.Iam.Application.Users.UnlockUser;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Staff;

// ---------------------------------------------------------------------------
// Nhân sự thuộc Organizer: 1 email = 1 hồ sơ = 1 tài khoản, vai trò cố định.
// Mọi thao tác chỉ trên hồ sơ của chính Organizer đang đăng nhập.
// ---------------------------------------------------------------------------

public sealed record OrganizerStaffEventRefDto(Guid EventId, string EventName, DateOnly EventDate, DateOnly? EndDate);

public sealed record OrganizerStaffDto(
    Guid Id,
    string Email,
    string FullName,
    string? Phone,
    string Role,
    string Status,
    Guid? UserId,
    bool HasAccount,
    string? Username,
    bool AccountLocked,
    /// <summary>Email tạm (dữ liệu cũ hoặc bị đổi conflict.* khi migrate): cần sửa thành email thật.</summary>
    bool EmailNeedsFix,
    DateTime? ActivatedAt,
    DateTime? RemovedAt,
    DateTime CreatedAt,
    int UpcomingEventCount,
    OrganizerStaffEventRefDto? NextEvent,
    /// <summary>Tên giải đã bắt đầu, chưa kết thúc mà nhân sự đang làm: khoá sửa thông tin / xoá khỏi Organizer.</summary>
    string? OnDutyEventName = null);

public sealed record OrganizerStaffAssignmentDto(
    Guid MemberId,
    Guid EventId,
    string EventName,
    string EventStatus,
    DateOnly EventDate,
    DateOnly? EndDate,
    string Status,
    string? StationId,
    string? StationLabel,
    bool Upcoming,
    /// <summary>Giải đã bắt đầu: không đổi vị trí / gỡ được nữa.</summary>
    bool Started = false);

public sealed record OrganizerStaffDetailDto(
    OrganizerStaffDto Staff,
    IReadOnlyList<OrganizerStaffAssignmentDto> Upcoming,
    IReadOnlyList<OrganizerStaffAssignmentDto> Past);

public sealed record StaffScheduleConflictDto(Guid EventId, string EventName, DateOnly EventDate, DateOnly? EndDate);

/// <summary>
/// Kết quả tìm email: found (hồ sơ của mình), removed (hồ sơ của mình đã xoá), released (Organizer khác đã xoá,
/// thêm lại được bằng tài khoản cũ), not_found, taken (đang thuộc Organizer khác).
/// </summary>
public sealed record StaffLookupResult(
    string Status,
    OrganizerStaffDto? Staff,
    string? Role,
    bool AlreadyInEvent,
    IReadOnlyList<StaffScheduleConflictDto> Conflicts);

public sealed record CreateOrganizerStaffRequest(
    string Email,
    string FullName,
    string? Phone,
    string? Role,
    string? Password = null);

public sealed record UpdateOrganizerStaffRequest(string FullName, string? Phone, string? Email = null);

public sealed record ProvisionOrganizerStaffRequest(string? Password = null);

public sealed record SetOrganizerStaffLockRequest(bool Locked);

/// <summary>
/// Kết quả tạo nhân sự / cấp tài khoản. <see cref="Reused"/> = dùng lại tài khoản đã được Organizer khác giải phóng
/// (không có mật khẩu mới).
/// </summary>
public sealed record OrganizerStaffAccountResult(
    OrganizerStaffDto Staff,
    bool Reused,
    string? Username,
    string? Password,
    bool PasswordSentByEmail);

public sealed record OrganizerStaffPasswordResult(string Username, string Password, bool PasswordSentByEmail);

public sealed record RemoveOrganizerStaffResult(int RevokedAssignments);

public sealed record ListOrganizerStaffQuery(string? Role, string? Status, string? Q) : IRequest<IReadOnlyList<OrganizerStaffDto>>;
public sealed record GetOrganizerStaffQuery(Guid StaffId) : IRequest<OrganizerStaffDetailDto>;
public sealed record LookupOrganizerStaffQuery(string? Email, Guid? EventId) : IRequest<StaffLookupResult>;
public sealed record CreateOrganizerStaffCommand(CreateOrganizerStaffRequest Body) : IRequest<OrganizerStaffAccountResult>;
public sealed record UpdateOrganizerStaffCommand(Guid StaffId, UpdateOrganizerStaffRequest Body) : IRequest<OrganizerStaffDto>;
public sealed record ProvisionOrganizerStaffAccountCommand(Guid StaffId, ProvisionOrganizerStaffRequest? Body)
    : IRequest<OrganizerStaffAccountResult>;
public sealed record ResetOrganizerStaffPasswordCommand(Guid StaffId) : IRequest<OrganizerStaffPasswordResult>;
public sealed record SetOrganizerStaffLockCommand(Guid StaffId, SetOrganizerStaffLockRequest Body) : IRequest;
public sealed record RemoveOrganizerStaffCommand(Guid StaffId) : IRequest<RemoveOrganizerStaffResult>;
public sealed record RestoreOrganizerStaffCommand(Guid StaffId) : IRequest<OrganizerStaffDto>;

internal static class OrganizerStaffMapper
{
    public static string ToStatusApi(OrganizerStaffStatus status) => status switch
    {
        OrganizerStaffStatus.Invited => "invited",
        OrganizerStaffStatus.Active => "active",
        OrganizerStaffStatus.Removed => "removed",
        _ => status.ToString().ToLowerInvariant()
    };

    public static OrganizerStaffStatus? ParseStatus(string? status) => (status ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "" or "all" or "locked" => null,
        "invited" => OrganizerStaffStatus.Invited,
        "active" => OrganizerStaffStatus.Active,
        "removed" => OrganizerStaffStatus.Removed,
        _ => throw new DomainException("Trạng thái không hợp lệ (invited|active|locked|removed).")
    };

    public static OrganizerStaffDto ToDto(
        OrganizerStaff p,
        UserAccessSummaryDto? account,
        IReadOnlyList<StaffAssignmentWithEvent> openAssignments,
        DateOnly todayVietnam)
    {
        var upcoming = openAssignments
            .Where(a => a.Member.OrganizerStaffId == p.Id
                        && a.EventStatus != RaceEventStatus.Cancelled
                        && StaffSchedule.NotEnded(a.EventDate, a.EndDate, todayVietnam))
            .OrderBy(a => a.EventDate)
            .ToList();
        var next = upcoming.FirstOrDefault();
        var utcNow = DateTime.UtcNow;
        var onDuty = openAssignments.FirstOrDefault(a => a.Member.OrganizerStaffId == p.Id && StaffEditLock.IsOnDuty(a, utcNow));
        return new OrganizerStaffDto(
            p.Id,
            p.Email,
            p.FullName,
            p.Phone,
            EventStaffMapper.ToRoleApi(p.Role),
            ToStatusApi(p.Status),
            p.UserId,
            p.UserId is not null,
            account?.Username,
            account?.IsLocked ?? false,
            p.HasPlaceholderEmail,
            p.ActivatedAtUtc,
            p.RemovedAtUtc,
            p.CreatedAtUtc,
            upcoming.Count,
            next is null ? null : new OrganizerStaffEventRefDto(next.Member.EventId, next.EventName, next.EventDate, next.EndDate),
            onDuty?.EventName);
    }

    public static async Task<OrganizerStaffDto> ToDtoAsync(
        OrganizerStaff profile,
        IEventStaffMemberRepository staff,
        IMediator mediator,
        CancellationToken ct)
    {
        var summaries = await EventStaffMapper.SummariesAsync(mediator, [profile.UserId], ct);
        var open = await staff.ListOpenByProfilesWithEventsAsync([profile.Id], ct);
        return ToDto(
            profile,
            profile.UserId is { } uid ? summaries.GetValueOrDefault(uid) : null,
            open,
            RaceLocalTime.Today(DateTime.UtcNow));
    }

    /// <summary>Hồ sơ của Organizer đang đăng nhập (không tìm thấy nếu thuộc Organizer khác).</summary>
    public static async Task<OrganizerStaff> GetOwnAsync(
        IOrganizerStaffRepository profiles,
        ICurrentUserAccessor currentUser,
        Guid staffId,
        CancellationToken ct)
    {
        var organizerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var profile = await profiles.GetByIdAsync(staffId, ct);
        if (profile is null || profile.OrganizerUserId != organizerId)
        {
            throw new DomainException("Không tìm thấy nhân sự.");
        }

        return profile;
    }
}

internal static class StaffEmailRules
{
    public static bool IsEmail(string? value)
        => !string.IsNullOrWhiteSpace(value)
           && new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(value.Trim());
}

public sealed class ListOrganizerStaffQueryHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListOrganizerStaffQuery, IReadOnlyList<OrganizerStaffDto>>
{
    public async Task<IReadOnlyList<OrganizerStaffDto>> Handle(ListOrganizerStaffQuery request, CancellationToken cancellationToken)
    {
        var organizerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        EventStaffRole? role = string.IsNullOrWhiteSpace(request.Role) ? null : EventStaffMapper.ParseRole(request.Role);
        var status = OrganizerStaffMapper.ParseStatus(request.Status);
        var list = await profiles.ListByOrganizerAsync(organizerId, role, status, request.Q, cancellationToken);
        var summaries = await EventStaffMapper.SummariesAsync(mediator, list.Select(p => p.UserId), cancellationToken);
        var open = await staff.ListOpenByProfilesWithEventsAsync(list.Select(p => p.Id).ToArray(), cancellationToken);
        var today = RaceLocalTime.Today(DateTime.UtcNow);

        var result = list
            .Select(p => OrganizerStaffMapper.ToDto(
                p,
                p.UserId is { } uid ? summaries.GetValueOrDefault(uid) : null,
                open,
                today))
            .ToList();
        if (string.Equals(request.Status?.Trim(), "locked", StringComparison.OrdinalIgnoreCase))
        {
            result = result.Where(x => x.AccountLocked).ToList();
        }

        return result;
    }
}

public sealed class GetOrganizerStaffQueryHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetOrganizerStaffQuery, OrganizerStaffDetailDto>
{
    public async Task<OrganizerStaffDetailDto> Handle(GetOrganizerStaffQuery request, CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        var dto = await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, cancellationToken);
        var utcNow = DateTime.UtcNow;
        var today = RaceLocalTime.Today(utcNow);
        var assignments = (await staff.ListByProfileWithEventsAsync(profile.Id, cancellationToken))
            .Select(a =>
            {
                var upcoming = StaffSchedule.NotEnded(a.EventDate, a.EndDate, today);
                return new OrganizerStaffAssignmentDto(
                    a.Member.Id,
                    a.Member.EventId,
                    a.EventName,
                    RaceEventDtoMapper.ToApiStatus(a.EventStatus),
                    a.EventDate,
                    a.EndDate,
                    EventStaffMapper.ToStatusApi(a.Member.Status),
                    a.Member.StationId,
                    a.Member.StationLabel,
                    upcoming,
                    StaffEditLock.HasStarted(a.EventStatus, a.EventDate, a.StartTime, utcNow));
            })
            .ToList();

        return new OrganizerStaffDetailDto(
            dto,
            assignments.Where(a => a.Upcoming).OrderBy(a => a.EventDate).ToList(),
            assignments.Where(a => !a.Upcoming).OrderByDescending(a => a.EventDate).ToList());
    }
}

public sealed class LookupOrganizerStaffQueryHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IRaceEventRepository events,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<LookupOrganizerStaffQuery, StaffLookupResult>
{
    public async Task<StaffLookupResult> Handle(LookupOrganizerStaffQuery request, CancellationToken cancellationToken)
    {
        var organizerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (!StaffEmailRules.IsEmail(request.Email))
        {
            throw new DomainException("Email không hợp lệ.");
        }

        var email = OrganizerStaff.NormalizeEmail(request.Email);
        RaceEvent? race = null;
        if (request.EventId is { } eventId)
        {
            race = await ListEventStaffQueryHandler.EnsureOrganizerAsync(events, currentUser, eventId, cancellationToken);
            if (race.OrganizerUserId != organizerId)
            {
                throw new DomainException("Bạn không phải chủ giải này.");
            }
        }

        var holder = await profiles.GetHolderByEmailAsync(email, cancellationToken);
        if (holder is not null)
        {
            if (holder.OrganizerUserId != organizerId)
            {
                return new StaffLookupResult("taken", null, null, false, []);
            }

            var dto = await OrganizerStaffMapper.ToDtoAsync(holder, staff, mediator, cancellationToken);
            var alreadyInEvent = false;
            IReadOnlyList<StaffScheduleConflictDto> conflicts = [];
            if (race is not null)
            {
                alreadyInEvent = await staff.GetOpenAssignmentAsync(race.Id, holder.Id, cancellationToken) is not null;
                conflicts = (await staff.ListScheduleConflictsAsync(
                        holder.Id,
                        race.Id,
                        race.EventDate,
                        StaffSchedule.LastDay(race.EventDate, race.EndDate),
                        cancellationToken))
                    .Select(c => new StaffScheduleConflictDto(c.EventId, c.EventName, c.EventDate, c.EndDate))
                    .ToList();
            }

            return new StaffLookupResult("found", dto, dto.Role, alreadyInEvent, conflicts);
        }

        var removed = await profiles.ListRemovedByEmailAsync(email, cancellationToken);
        var mine = removed.FirstOrDefault(p => p.OrganizerUserId == organizerId);
        if (mine is not null)
        {
            var dto = await OrganizerStaffMapper.ToDtoAsync(mine, staff, mediator, cancellationToken);
            return new StaffLookupResult("removed", dto, dto.Role, false, []);
        }

        var released = await OrganizerStaffReuse.FindReleasedAsync(profiles, removed, cancellationToken);
        if (released is not null)
        {
            return new StaffLookupResult("released", null, EventStaffMapper.ToRoleApi(released.Role), false, []);
        }

        return new StaffLookupResult("not_found", null, null, false, []);
    }
}

internal static class OrganizerStaffReuse
{
    /// <summary>
    /// Hồ sơ đã xoá (mới nhất) còn tài khoản và tài khoản đó chưa thuộc hồ sơ nào khác: Organizer khác dùng lại được.
    /// </summary>
    public static async Task<OrganizerStaff?> FindReleasedAsync(
        IOrganizerStaffRepository profiles,
        IReadOnlyList<OrganizerStaff> removedByEmail,
        CancellationToken ct)
    {
        foreach (var candidate in removedByEmail)
        {
            if (candidate.UserId is not { } userId)
            {
                continue;
            }

            if (await profiles.GetHolderByUserIdAsync(userId, ct) is null)
            {
                return candidate;
            }
        }

        return null;
    }
}

public sealed class CreateOrganizerStaffCommandValidator : AbstractValidator<CreateOrganizerStaffCommand>
{
    public CreateOrganizerStaffCommandValidator()
    {
        RuleFor(x => x.Body).NotNull();
        RuleFor(x => x.Body.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email bắt buộc.")
            .MaximumLength(OrganizerStaff.MaxEmailLength)
            .Must(StaffEmailRules.IsEmail).WithMessage("Email không hợp lệ.")
            .Must(e => !OrganizerStaff.IsInternalEmail(e)).WithMessage("Hãy dùng email thật của nhân sự.");
        RuleFor(x => x.Body.FullName).NotEmpty().MaximumLength(OrganizerStaff.MaxFullNameLength);
        RuleFor(x => x.Body.Phone).MaximumLength(20);
        RuleFor(x => x.Body.Password)
            .MinimumLength(8)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Password));
    }
}

/// <summary>
/// Tạo nhân sự: email mới → tạo tài khoản, gửi username + mật khẩu về email. Email đã được Organizer khác giải phóng →
/// hồ sơ mới dùng lại đúng tài khoản, vai trò cũ, luôn mở khoá tài khoản, gửi email «đã được thêm vào ban tổ chức».
/// Email gửi sau khi lưu.
/// </summary>
public sealed class CreateOrganizerStaffCommandHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    StaffNotifier notifier,
    ILogger<CreateOrganizerStaffCommandHandler> logger) : IRequestHandler<CreateOrganizerStaffCommand, OrganizerStaffAccountResult>
{
    public async Task<OrganizerStaffAccountResult> Handle(CreateOrganizerStaffCommand request, CancellationToken cancellationToken)
    {
        var organizerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var body = request.Body;
        var email = OrganizerStaff.NormalizeEmail(body.Email);

        var holder = await profiles.GetHolderByEmailAsync(email, cancellationToken);
        if (holder is not null)
        {
            if (holder.OrganizerUserId == organizerId)
            {
                throw new DomainException("Email đã có trong danh sách nhân sự của bạn.", StaffErrorCodes.AlreadyExists);
            }

            throw new StaffConflictException("Email này đang là nhân sự của ban tổ chức khác.", StaffErrorCodes.EmailTaken);
        }

        var removed = await profiles.ListRemovedByEmailAsync(email, cancellationToken);
        if (removed.Any(p => p.OrganizerUserId == organizerId))
        {
            throw new DomainException(
                "Nhân sự này đã bị xoá khỏi danh sách của bạn. Hãy bấm Khôi phục.",
                StaffErrorCodes.Removed);
        }

        var released = await OrganizerStaffReuse.FindReleasedAsync(profiles, removed, cancellationToken);
        if (released is not null)
        {
            return await ReuseAsync(organizerId, released, body, cancellationToken);
        }

        return await CreateNewAsync(organizerId, email, body, cancellationToken);
    }

    private async Task<OrganizerStaffAccountResult> ReuseAsync(
        Guid organizerId,
        OrganizerStaff released,
        CreateOrganizerStaffRequest body,
        CancellationToken ct)
    {
        var profile = OrganizerStaff.CreateFromReleased(organizerId, released, body.FullName, body.Phone);
        await profiles.AddAsync(profile, ct);
        await SaveAsync(ct);

        // Tài khoản có thể đang khoá từ trước (khoá tạm thời rồi bị xoá): luôn mở khoá.
        await OrganizerStaffAccount.UnlockAsync(mediator, logger, profile, ct);
        await notifier.SendAddedToOrganizerAsync(profile, ct);

        var dto = await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, ct);
        return new OrganizerStaffAccountResult(dto, Reused: true, dto.Username, Password: null, PasswordSentByEmail: false);
    }

    private async Task<OrganizerStaffAccountResult> CreateNewAsync(
        Guid organizerId,
        string email,
        CreateOrganizerStaffRequest body,
        CancellationToken ct)
    {
        var role = EventStaffMapper.ParseRole(body.Role);
        var profile = OrganizerStaff.Create(organizerId, email, role, body.FullName, body.Phone);

        var account = await mediator.Send(
            new ProvisionStaffAccountCommand(
                email,
                profile.FullName,
                StaffNotifier.IamRoleName(role),
                profile.Phone,
                EventName: null,
                StationLabel: null,
                InitialPassword: string.IsNullOrWhiteSpace(body.Password) ? null : body.Password,
                SendEmail: false),
            ct);
        profile.LinkUser(account.UserId);
        await profiles.AddAsync(profile, ct);
        try
        {
            await SaveAsync(ct);
        }
        catch
        {
            // Tài khoản IAM đã tạo nhưng hồ sơ không lưu được: khoá để không còn tài khoản mồ côi đăng nhập được.
            await OrganizerStaffAccount.LockAsync(mediator, logger, account.UserId, ct);
            throw;
        }

        var sent = await notifier.SendAccountCreatedAsync(profile, account, ct);
        var dto = await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, ct);
        return new OrganizerStaffAccountResult(dto, Reused: false, account.Username, account.PlainPassword, sent);
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (StaffDbErrors.IsUniqueViolation(ex))
        {
            throw new StaffConflictException(
                "Email này vừa được ban tổ chức khác thêm. Vui lòng tải lại.",
                StaffErrorCodes.EmailTaken);
        }
    }
}

internal static class OrganizerStaffAccount
{
    public static async Task UnlockAsync(IMediator mediator, ILogger logger, OrganizerStaff profile, CancellationToken ct)
    {
        if (profile.UserId is not { } userId)
        {
            return;
        }

        try
        {
            await mediator.Send(new UnlockUserCommand(userId), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not unlock staff account {UserId} for profile {StaffId}", userId, profile.Id);
        }
    }

    public static async Task LockAsync(IMediator mediator, ILogger logger, Guid userId, CancellationToken ct)
    {
        try
        {
            await mediator.Send(new LockUserCommand(userId), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not lock staff account {UserId}", userId);
        }
    }
}

public sealed class UpdateOrganizerStaffCommandValidator : AbstractValidator<UpdateOrganizerStaffCommand>
{
    public UpdateOrganizerStaffCommandValidator()
    {
        RuleFor(x => x.StaffId).NotEmpty();
        RuleFor(x => x.Body.FullName).NotEmpty().MaximumLength(OrganizerStaff.MaxFullNameLength);
        RuleFor(x => x.Body.Phone).MaximumLength(OrganizerStaff.MaxPhoneLength);
        RuleFor(x => x.Body.Email)
            .Must(StaffEmailRules.IsEmail).WithMessage("Email không hợp lệ.")
            .MaximumLength(OrganizerStaff.MaxEmailLength)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Email));
    }
}

public sealed class UpdateOrganizerStaffCommandHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser) : IRequestHandler<UpdateOrganizerStaffCommand, OrganizerStaffDto>
{
    public async Task<OrganizerStaffDto> Handle(UpdateOrganizerStaffCommand request, CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        StaffEditLock.EnsureNotOnDuty(
            await staff.ListOpenByProfilesWithEventsAsync([profile.Id], cancellationToken),
            DateTime.UtcNow);
        var nextEmail = string.IsNullOrWhiteSpace(request.Body.Email) ? null : OrganizerStaff.NormalizeEmail(request.Body.Email);
        if (nextEmail is not null && nextEmail != profile.Email)
        {
            if (await profiles.GetHolderByEmailAsync(nextEmail, cancellationToken) is not null)
            {
                throw new StaffConflictException("Email này đã là nhân sự của một ban tổ chức.", StaffErrorCodes.EmailTaken);
            }
        }

        profile.UpdateProfile(request.Body.FullName, request.Body.Phone, nextEmail);
        profiles.Update(profile);
        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (StaffDbErrors.IsUniqueViolation(ex))
        {
            throw new StaffConflictException("Email này vừa được dùng cho nhân sự khác. Vui lòng tải lại.", StaffErrorCodes.EmailTaken);
        }

        return await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, cancellationToken);
    }
}

/// <summary>
/// Cấp tài khoản cho hồ sơ cũ chưa có tài khoản (UserId NULL), gắn tài khoản vào các phân công ở giải chưa kết thúc.
/// </summary>
public sealed class ProvisionOrganizerStaffAccountCommandHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    StaffNotifier notifier,
    ILogger<ProvisionOrganizerStaffAccountCommandHandler> logger)
    : IRequestHandler<ProvisionOrganizerStaffAccountCommand, OrganizerStaffAccountResult>
{
    public async Task<OrganizerStaffAccountResult> Handle(
        ProvisionOrganizerStaffAccountCommand request,
        CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        profile.EnsureNotRemoved();
        if (profile.UserId is not null)
        {
            throw new DomainException("Nhân sự đã có tài khoản.");
        }

        if (profile.HasPlaceholderEmail)
        {
            throw new DomainException("Cần sửa email thật của nhân sự trước khi cấp tài khoản.");
        }

        var password = request.Body?.Password;
        if (!string.IsNullOrWhiteSpace(password) && (password.Length < 8 || password.Length > 100))
        {
            throw new DomainException("Mật khẩu từ 8 đến 100 ký tự.");
        }

        var account = await mediator.Send(
            new ProvisionStaffAccountCommand(
                profile.Email,
                profile.FullName,
                StaffNotifier.IamRoleName(profile.Role),
                profile.Phone,
                EventName: null,
                StationLabel: null,
                InitialPassword: string.IsNullOrWhiteSpace(password) ? null : password,
                SendEmail: false),
            cancellationToken);

        profile.LinkUser(account.UserId);
        profiles.Update(profile);
        var today = RaceLocalTime.Today(DateTime.UtcNow);
        foreach (var assignment in await staff.ListByProfileWithEventsAsync(profile.Id, cancellationToken))
        {
            if (assignment.Member.Status != EventStaffStatus.Revoked
                && assignment.Member.UserId is null
                && StaffSchedule.NotEnded(assignment.EventDate, assignment.EndDate, today))
            {
                assignment.Member.LinkUser(account.UserId);
            }
        }

        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await OrganizerStaffAccount.LockAsync(mediator, logger, account.UserId, cancellationToken);
            throw;
        }

        var sent = await notifier.SendAccountCreatedAsync(profile, account, cancellationToken);
        var dto = await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, cancellationToken);
        return new OrganizerStaffAccountResult(dto, Reused: false, account.Username, account.PlainPassword, sent);
    }
}

public sealed class ResetOrganizerStaffPasswordCommandHandler(
    IOrganizerStaffRepository profiles,
    ICurrentUserAccessor currentUser,
    IMediator mediator) : IRequestHandler<ResetOrganizerStaffPasswordCommand, OrganizerStaffPasswordResult>
{
    public async Task<OrganizerStaffPasswordResult> Handle(
        ResetOrganizerStaffPasswordCommand request,
        CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        profile.EnsureNotRemoved();
        if (profile.UserId is not { } userId)
        {
            throw new DomainException("Nhân sự chưa có tài khoản đăng nhập.", StaffErrorCodes.NoAccount);
        }

        var reset = await mediator.Send(
            new ResetStaffCredentialsCommand(
                userId,
                profile.HasPlaceholderEmail ? null : profile.Email,
                profile.FullName,
                EventName: null),
            cancellationToken);
        return new OrganizerStaffPasswordResult(reset.Username, reset.PlainPassword, reset.PasswordSentByEmail);
    }
}

public sealed class SetOrganizerStaffLockCommandHandler(
    IOrganizerStaffRepository profiles,
    ICurrentUserAccessor currentUser,
    IMediator mediator) : IRequestHandler<SetOrganizerStaffLockCommand>
{
    public async Task Handle(SetOrganizerStaffLockCommand request, CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        profile.EnsureNotRemoved();
        if (profile.UserId is not { } userId)
        {
            throw new DomainException("Nhân sự chưa có tài khoản đăng nhập.", StaffErrorCodes.NoAccount);
        }

        if (request.Body.Locked)
        {
            await mediator.Send(new LockUserCommand(userId), cancellationToken);
        }
        else
        {
            await mediator.Send(new UnlockUserCommand(userId), cancellationToken);
        }
    }
}

/// <summary>
/// «Xoá khỏi Organizer»: hồ sơ Removed (email được giải phóng), gỡ khỏi các giải chưa kết thúc
/// (giải đã qua giữ lại làm lịch sử), khoá tài khoản sau khi lưu. Không xoá tài khoản IAM.
/// </summary>
public sealed class RemoveOrganizerStaffCommandHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    ILogger<RemoveOrganizerStaffCommandHandler> logger) : IRequestHandler<RemoveOrganizerStaffCommand, RemoveOrganizerStaffResult>
{
    public async Task<RemoveOrganizerStaffResult> Handle(RemoveOrganizerStaffCommand request, CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        if (profile.IsRemoved)
        {
            return new RemoveOrganizerStaffResult(0);
        }

        var today = RaceLocalTime.Today(DateTime.UtcNow);
        var revoked = 0;
        var assignments = await staff.ListByProfileWithEventsAsync(profile.Id, cancellationToken);
        StaffEditLock.EnsureNotOnDuty(assignments, DateTime.UtcNow);
        foreach (var assignment in assignments)
        {
            if (assignment.Member.Status != EventStaffStatus.Revoked
                && StaffSchedule.NotEnded(assignment.EventDate, assignment.EndDate, today))
            {
                assignment.Member.Revoke();
                revoked++;
            }
        }

        profile.Remove(DateTime.UtcNow);
        profiles.Update(profile);
        await uow.SaveChangesAsync(cancellationToken);

        if (profile.UserId is { } userId)
        {
            await OrganizerStaffAccount.LockAsync(mediator, logger, userId, cancellationToken);
        }

        return new RemoveOrganizerStaffResult(revoked);
    }
}

/// <summary>
/// Khôi phục hồ sơ đã xoá khi email (và tài khoản) chưa thuộc Organizer khác. Luôn mở khoá tài khoản sau khi lưu.
/// Không tự phân công lại.
/// </summary>
public sealed class RestoreOrganizerStaffCommandHandler(
    IOrganizerStaffRepository profiles,
    IEventStaffMemberRepository staff,
    IEventUnitOfWork uow,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    ILogger<RestoreOrganizerStaffCommandHandler> logger) : IRequestHandler<RestoreOrganizerStaffCommand, OrganizerStaffDto>
{
    public async Task<OrganizerStaffDto> Handle(RestoreOrganizerStaffCommand request, CancellationToken cancellationToken)
    {
        var profile = await OrganizerStaffMapper.GetOwnAsync(profiles, currentUser, request.StaffId, cancellationToken);
        if (!profile.IsRemoved)
        {
            throw new DomainException("Nhân sự chưa bị xoá.");
        }

        var emailHolder = await profiles.GetHolderByEmailAsync(profile.Email, cancellationToken);
        var accountHolder = profile.UserId is { } userId
            ? await profiles.GetHolderByUserIdAsync(userId, cancellationToken)
            : null;
        if (emailHolder is not null || accountHolder is not null)
        {
            throw new StaffConflictException("Email này đã thuộc ban tổ chức khác, không khôi phục được.", StaffErrorCodes.EmailTaken);
        }

        profile.Restore();
        profiles.Update(profile);
        try
        {
            await uow.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (StaffDbErrors.IsUniqueViolation(ex))
        {
            throw new StaffConflictException(
                "Email này vừa được ban tổ chức khác thêm, không khôi phục được. Vui lòng tải lại.",
                StaffErrorCodes.EmailTaken);
        }

        // Tài khoản bị khoá khi xoá (hoặc khoá tạm thời từ trước): luôn mở khoá.
        await OrganizerStaffAccount.UnlockAsync(mediator, logger, profile, cancellationToken);
        return await OrganizerStaffMapper.ToDtoAsync(profile, staff, mediator, cancellationToken);
    }
}
