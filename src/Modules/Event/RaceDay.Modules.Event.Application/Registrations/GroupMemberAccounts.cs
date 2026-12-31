using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Application.Validation;

namespace RaceDay.Modules.Event.Application.Registrations;

public enum GroupMemberAccountKind
{
    /// <summary>Chưa có tài khoản, hoặc tài khoản chưa xác thực email: trưởng nhóm nhập thông tin.</summary>
    None,
    /// <summary>Có tài khoản dùng được: thông tin lấy từ hồ sơ.</summary>
    Found,
    /// <summary>Tài khoản bị khóa hoặc là tài khoản nhân sự giải.</summary>
    Unavailable
}

/// <summary>Năm ô lấy từ hồ sơ của thành viên. Null = hồ sơ chưa có hoặc sai dạng, trưởng nhóm phải nhập ô đó.</summary>
public sealed record GroupMemberProfile(string? FullName, string? Gender, DateOnly? DateOfBirth, string? Phone, string? IdNumber)
{
    public static GroupMemberProfile From(User account, string? documentType, DateOnly today) => new(
        string.IsNullOrWhiteSpace(account.FullName) ? null : account.FullName.Trim(),
        account.Gender == Iam.Domain.Users.Gender.Unknown ? null : account.Gender.ToString(),
        InputRules.IsValidDateOfBirth(account.DateOfBirth, today) ? account.DateOfBirth : null,
        InputRules.IsValidVietnamPhone(account.Phone) ? account.Phone!.Trim() : null,
        IdentityDocuments.IsNumberValid(documentType, account.IdNumber) ? account.IdNumber!.Trim() : null);

    public IReadOnlyList<string> MissingFields => MissingOf(FullName, Gender, DateOfBirth, Phone, IdNumber);

    public static IReadOnlyList<string> MissingOf(string? fullName, string? gender, DateOnly? dateOfBirth, string? phone, string? idNumber)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(fullName)) missing.Add(ProfileFields.FullName);
        if (string.IsNullOrWhiteSpace(gender)) missing.Add(ProfileFields.Gender);
        if (dateOfBirth is null) missing.Add(ProfileFields.DateOfBirth);
        if (!InputRules.IsValidVietnamPhone(phone)) missing.Add(ProfileFields.Phone);
        if (string.IsNullOrWhiteSpace(idNumber)) missing.Add(ProfileFields.IdNumber);
        return missing;
    }
}

public sealed record GroupMemberAccount(GroupMemberAccountKind Kind, Guid? UserId = null, GroupMemberProfile? Profile = null);

/// <summary>Tìm tài khoản của người được đăng ký hộ theo email. Dùng chung cho bước tra email và bước tạo đơn nhóm.</summary>
public sealed class GroupMemberAccounts(IUserRepository accounts, IRoleRepository roles, IIdentityPhotoQuery photos,
    IEventRegistrationRepository registrations)
{
    /// <summary>Tài khoản nhân sự không dùng được trang của VĐV nên không nhận vé được. Gồm cả tên cũ của Race-staff.</summary>
    private static readonly HashSet<string> StaffRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Race-staff", "RaceStaff", "Race_staff", "Photographer", "Coordinator", "Volunteer"
    };

    public async Task<GroupMemberAccount> FindAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var account = await accounts.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (account is null) return new GroupMemberAccount(GroupMemberAccountKind.None);
        if (account.Status == UserStatus.Locked) return new GroupMemberAccount(GroupMemberAccountKind.Unavailable);
        if (!account.EmailVerified) return new GroupMemberAccount(GroupMemberAccountKind.None);

        var role = await roles.GetByIdAsync(account.RoleId, cancellationToken);
        if (role is not null && StaffRoles.Contains(role.RoleName.Trim()))
            return new GroupMemberAccount(GroupMemberAccountKind.Unavailable);

        var photo = await photos.GetAsync(account.Id, cancellationToken);
        return new GroupMemberAccount(GroupMemberAccountKind.Found, account.Id,
            GroupMemberProfile.From(account, photo?.DocumentType, RaceLocalTime.Today(DateTime.UtcNow)));
    }

    /// <summary>Mỗi tài khoản một vé trên một giải, kể cả khi vé cũ dùng email khác.</summary>
    public async Task<bool> HoldsTicketAsync(Guid userId, Guid eventId, CancellationToken cancellationToken)
        => (await registrations.ListByRunnerAsync(userId, cancellationToken)).Any(r => r.EventId == eventId && r.IsHeldByRunner
            && RunnerSiblings.IsHoldingIdNumber(r, DateTime.UtcNow));
}
