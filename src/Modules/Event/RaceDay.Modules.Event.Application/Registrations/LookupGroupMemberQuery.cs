using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>Trưởng nhóm nhập email của người được đăng ký hộ; có tài khoản thì form tự điền từ hồ sơ.</summary>
public sealed record LookupGroupMemberQuery(Guid EventId, string? Email) : IRequest<GroupMemberLookupDto>;

/// <summary>
/// Họ tên và giới tính hiện đủ; ngày sinh, số điện thoại, số giấy tờ đã che (<see cref="PrivacyMask"/>).
/// Giá trị thật chỉ được lấy ở server khi tạo đơn. <paramref name="MissingFields"/> là các ô trưởng nhóm phải nhập.
/// </summary>
public sealed record GroupMemberLookupDto(
    string Status,
    string? FullName = null,
    string? Gender = null,
    string? DateOfBirth = null,
    string? Phone = null,
    string? IdNumber = null,
    IReadOnlyList<string>? MissingFields = null)
{
    public const string Found = "found";
    public const string NoAccount = "no_account";
    public const string AlreadyRegistered = "already_registered";
    public const string Self = "self";
    public const string Unavailable = "unavailable";
}

public sealed class LookupGroupMemberQueryValidator : AbstractValidator<LookupGroupMemberQuery>
{
    public LookupGroupMemberQueryValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Email).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Hãy nhập email của người được đăng ký hộ.")
            .Must(email => email!.Trim().Length <= 100).WithMessage("Email tối đa 100 ký tự.")
            .EmailAddress().WithMessage("Email không hợp lệ.");
    }
}

public sealed class LookupGroupMemberQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    GroupMemberAccounts memberAccounts,
    RaceDay.Modules.Iam.Application.Abstractions.IUserRepository accounts,
    IProfileCompletenessQuery? profiles = null) : IRequestHandler<LookupGroupMemberQuery, GroupMemberLookupDto>
{
    public async Task<GroupMemberLookupDto> Handle(LookupGroupMemberQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        race.EnsureAcceptsRegistration();
        await ProfileCompletenessGuard.EnsureAsync(profiles, userId, "đăng ký giải", cancellationToken);

        var email = TicketClaimPolicy.Normalize(request.Email!);
        var me = await accounts.GetByIdAsync(userId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy người dùng.");
        if (TicketClaimPolicy.Normalize(me.Email) == email) return new GroupMemberLookupDto(GroupMemberLookupDto.Self);

        var now = DateTime.UtcNow;
        var sameEmail = await registrations.ListActiveByEventAndEmailAsync(request.EventId, email, cancellationToken);
        if (sameEmail.Any(r => TicketClaimPolicy.EmailConflict(r, [email], now)))
            return new GroupMemberLookupDto(GroupMemberLookupDto.AlreadyRegistered);

        var account = await memberAccounts.FindAsync(email, cancellationToken);
        if (account is not { Kind: GroupMemberAccountKind.Found, UserId: { } memberId, Profile: { } profile })
        {
            return new GroupMemberLookupDto(account.Kind == GroupMemberAccountKind.Unavailable
                ? GroupMemberLookupDto.Unavailable : GroupMemberLookupDto.NoAccount);
        }

        // Web và app chỉ có số giấy tờ đã che nên không tự kiểm trùng được: phải kiểm ở đây.
        if (await memberAccounts.HoldsTicketAsync(memberId, request.EventId, cancellationToken)
            || await IsIdNumberTakenAsync(request.EventId, profile.IdNumber, now, cancellationToken))
        {
            return new GroupMemberLookupDto(GroupMemberLookupDto.AlreadyRegistered);
        }

        return new GroupMemberLookupDto(GroupMemberLookupDto.Found, profile.FullName, profile.Gender,
            profile.DateOfBirth is { } birth ? PrivacyMask.DateOfBirth(birth) : null,
            profile.Phone is { } phone ? PrivacyMask.Phone(phone) : null,
            profile.IdNumber is { } idNumber ? PrivacyMask.Text(idNumber) : null,
            profile.MissingFields);
    }

    private async Task<bool> IsIdNumberTakenAsync(Guid eventId, string? idNumber, DateTime now, CancellationToken cancellationToken)
        => RunnerIdNumber.Normalize(idNumber) is { } normalized
            && (await registrations.ListActiveByEventAndIdNumbersAsync(eventId, [normalized], cancellationToken))
                .Any(r => RunnerSiblings.IsHoldingIdNumber(r, now));
}
