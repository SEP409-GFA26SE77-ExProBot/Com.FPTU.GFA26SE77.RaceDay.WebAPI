using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Iam.Application.Users;

public sealed record UserDto(
    Guid Id,
    string Email,
    string Username,
    string FullName,
    string? Phone,
    DateOnly? DateOfBirth,
    GenderDto Gender,
    UserStatusDto Status,
    bool EmailVerified,
    Guid RoleId,
    string? RoleName,
    string? ProfileDescription,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? AvatarUrl = null,
    string? IdNumber = null,
    bool HasIdentityPhoto = false,
    DateTime? IdentityPhotoUploadedAt = null,
    /// <summary>cccd (CCCD hoặc thẻ Căn cước) hoặc passport; null khi chưa có ảnh.</summary>
    string? IdentityDocumentType = null,
    bool IsGuardianDocument = false,
    /// <summary>Các mục còn thiếu để đăng ký giải. Chỉ có ở hồ sơ của chính mình.</summary>
    IReadOnlyList<string>? MissingProfileFields = null);

internal static class UserDtoMapper
{
    /// <summary>Hồ sơ của chính người đang đăng nhập, kèm trạng thái ảnh giấy tờ và các mục còn thiếu.</summary>
    public static UserDto ToOwnDto(User user, string? roleName, IdentityPhoto? photo, bool profileRequired)
        => ToDto(user, roleName) with
        {
            HasIdentityPhoto = photo is not null,
            IdentityPhotoUploadedAt = photo?.UploadedAtUtc,
            IdentityDocumentType = photo?.DocumentType,
            IsGuardianDocument = photo?.IsGuardianDocument ?? false,
            MissingProfileFields = profileRequired
                ? ProfileCompleteness.Missing(user, photo, RaceLocalTime.Today(DateTime.UtcNow)) : []
        };

    public static UserDto ToDto(User user, string? roleName) => new(
        user.Id,
        user.Email,
        user.Username,
        user.FullName,
        user.Phone,
        user.DateOfBirth,
        user.Gender.ToDto(),
        user.Status.ToDto(),
        user.EmailVerified,
        user.RoleId,
        roleName,
        user.Profile?.Description,
        user.CreatedAt,
        user.UpdatedAt,
        user.Profile?.AvatarUrl,
        user.IdNumber);
}
