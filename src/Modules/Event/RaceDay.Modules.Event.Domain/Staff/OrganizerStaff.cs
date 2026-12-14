using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Staff;

public enum OrganizerStaffStatus
{
    /// <summary>Có hồ sơ, chưa đăng nhập lần nào.</summary>
    Invited = 0,
    Active = 1,
    /// <summary>Organizer đã «Xoá khỏi Organizer»: email được giải phóng cho Organizer khác.</summary>
    Removed = 2
}

/// <summary>
/// Hồ sơ nhân sự thuộc một Organizer (bảng organizer_staff). Một email là một nhân sự, một tài khoản,
/// một vai trò cố định. Phân công theo giải nằm ở <see cref="EventStaffMember"/>.
/// </summary>
public sealed class OrganizerStaff : AggregateRoot
{
    /// <summary>Domain email nội bộ của tài khoản staff và của email tạm (local.*, conflict.*).</summary>
    public const string InternalEmailDomain = "@staff.raceday.local";

    public const int MaxEmailLength = 100;
    public const int MaxFullNameLength = 100;
    public const int MaxPhoneLength = 30;

    public Guid OrganizerUserId { get; private set; }
    /// <summary>Tài khoản IAM. Chỉ NULL với dữ liệu cũ chưa cấp tài khoản.</summary>
    public Guid? UserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public EventStaffRole Role { get; private set; }
    public OrganizerStaffStatus Status { get; private set; } = OrganizerStaffStatus.Invited;
    public string FullName { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public DateTime? ActivatedAtUtc { get; private set; }
    public DateTime? RemovedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private OrganizerStaff()
    {
    }

    public bool IsRemoved => Status == OrganizerStaffStatus.Removed;

    /// <summary>Email tự sinh (dữ liệu cũ hoặc xung đột khi migrate), không gửi thư được.</summary>
    public bool HasPlaceholderEmail => IsInternalEmail(Email);

    /// <summary>Email bị đổi sang conflict.* khi migrate vì trùng với hồ sơ khác.</summary>
    public bool HasConflictEmail => Email.StartsWith("conflict.", StringComparison.OrdinalIgnoreCase)
        && HasPlaceholderEmail;

    public static OrganizerStaff Create(
        Guid organizerUserId,
        string email,
        EventStaffRole role,
        string fullName,
        string? phone)
    {
        if (organizerUserId == Guid.Empty)
        {
            throw new DomainException("Organizer không hợp lệ.");
        }

        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail.Length == 0)
        {
            throw new DomainException("Email bắt buộc.");
        }

        if (IsInternalEmail(normalizedEmail))
        {
            throw new DomainException("Hãy dùng email thật của nhân sự.");
        }

        var now = DateTime.UtcNow;
        return new OrganizerStaff
        {
            OrganizerUserId = organizerUserId,
            Email = normalizedEmail,
            Role = role,
            Status = OrganizerStaffStatus.Invited,
            FullName = RequireName(fullName),
            Phone = NormalizePhone(phone),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    /// <summary>
    /// Organizer khác thêm lại email đã được giải phóng: hồ sơ mới dùng lại đúng tài khoản và vai trò cũ.
    /// Tài khoản từng đăng nhập thì hồ sơ mới Active luôn.
    /// </summary>
    public static OrganizerStaff CreateFromReleased(
        Guid organizerUserId,
        OrganizerStaff released,
        string fullName,
        string? phone)
    {
        if (!released.IsRemoved || released.UserId is not { } userId)
        {
            throw new DomainException("Tài khoản này chưa được giải phóng.");
        }

        if (released.OrganizerUserId == organizerUserId)
        {
            throw new DomainException("Nhân sự này đã bị xoá khỏi danh sách của bạn, hãy dùng Khôi phục.");
        }

        var profile = Create(organizerUserId, released.Email, released.Role, fullName, phone);
        profile.UserId = userId;
        if (released.ActivatedAtUtc is { } activatedAt)
        {
            profile.Status = OrganizerStaffStatus.Active;
            profile.ActivatedAtUtc = activatedAt;
        }

        return profile;
    }

    public void LinkUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Tài khoản không hợp lệ.");
        }

        if (UserId is not null && UserId != userId)
        {
            throw new DomainException("Nhân sự đã có tài khoản.");
        }

        UserId = userId;
        Touch();
    }

    /// <summary>Sửa tên, SĐT. Email chỉ sửa được khi đang là email tạm (dữ liệu cũ).</summary>
    public void UpdateProfile(string fullName, string? phone, string? email = null)
    {
        EnsureNotRemoved();
        FullName = RequireName(fullName);
        Phone = NormalizePhone(phone);

        var nextEmail = email is null ? null : NormalizeEmail(email);
        if (!string.IsNullOrEmpty(nextEmail) && !string.Equals(nextEmail, Email, StringComparison.Ordinal))
        {
            if (!HasPlaceholderEmail)
            {
                throw new DomainException("Không đổi được email của nhân sự.");
            }

            if (IsInternalEmail(nextEmail))
            {
                throw new DomainException("Hãy dùng email thật của nhân sự.");
            }

            Email = nextEmail;
        }

        Touch();
    }

    /// <summary>Đăng nhập lần đầu: Invited → Active.</summary>
    public bool Activate(DateTime utcNow)
    {
        if (Status != OrganizerStaffStatus.Invited)
        {
            return false;
        }

        Status = OrganizerStaffStatus.Active;
        ActivatedAtUtc ??= utcNow;
        Touch();
        return true;
    }

    /// <summary>«Xoá khỏi Organizer»: giải phóng email. Không xoá tài khoản IAM.</summary>
    public void Remove(DateTime utcNow)
    {
        EnsureNotRemoved();
        Status = OrganizerStaffStatus.Removed;
        RemovedAtUtc = utcNow;
        Touch();
    }

    /// <summary>Khôi phục hồ sơ đã xoá. Không tự phân công lại.</summary>
    public void Restore()
    {
        if (!IsRemoved)
        {
            throw new DomainException("Nhân sự chưa bị xoá.");
        }

        Status = ActivatedAtUtc is null ? OrganizerStaffStatus.Invited : OrganizerStaffStatus.Active;
        RemovedAtUtc = null;
        Touch();
    }

    public void EnsureNotRemoved()
    {
        if (IsRemoved)
        {
            throw new DomainException("Nhân sự đã bị xoá khỏi danh sách của bạn.");
        }
    }

    public static bool IsInternalEmail(string? email)
        => !string.IsNullOrWhiteSpace(email)
           && email.Trim().EndsWith(InternalEmailDomain, StringComparison.OrdinalIgnoreCase);

    public static string NormalizeEmail(string? email)
        => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static string RequireName(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("Tên bắt buộc.");
        }

        var trimmed = fullName.Trim();
        if (trimmed.Length > MaxFullNameLength)
        {
            throw new DomainException($"Tên tối đa {MaxFullNameLength} ký tự.");
        }

        return trimmed;
    }

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var trimmed = phone.Trim();
        if (trimmed.Length > MaxPhoneLength)
        {
            throw new DomainException($"SĐT tối đa {MaxPhoneLength} ký tự.");
        }

        return trimmed;
    }

    private void Touch() => UpdatedAtUtc = DateTime.UtcNow;
}
