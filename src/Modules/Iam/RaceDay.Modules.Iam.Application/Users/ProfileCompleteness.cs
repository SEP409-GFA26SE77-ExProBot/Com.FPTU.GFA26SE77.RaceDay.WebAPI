using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Application.Users;

/// <summary>Nơi duy nhất quyết định hồ sơ đã đủ để đăng ký giải chưa và số giấy tờ có đúng dạng không.</summary>
public static class ProfileCompleteness
{
    public const string RequiredSetting = "Iam:RequireCompleteProfile";

    /// <summary>Mặc định bật. Chỉ tắt cho môi trường dùng dữ liệu seed, vì tài khoản seed không có ảnh.</summary>
    public static bool IsRequired(IConfiguration? configuration)
        => !bool.TryParse(configuration?[RequiredSetting], out var required) || required;

    public static IReadOnlyList<string> Missing(User user, IdentityPhoto? photo, DateOnly today)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(user.FullName)) missing.Add(ProfileFields.FullName);
        if (!InputRules.IsValidVietnamPhone(user.Phone)) missing.Add(ProfileFields.Phone);
        if (user.DateOfBirth is null || !InputRules.IsValidDateOfBirth(user.DateOfBirth, today)) missing.Add(ProfileFields.DateOfBirth);
        if (user.Gender == Gender.Unknown) missing.Add(ProfileFields.Gender);
        if (!IdentityDocuments.IsNumberValid(photo?.DocumentType, user.IdNumber)) missing.Add(ProfileFields.IdNumber);
        if (photo is null || !photo.IsUsableFor(user.DateOfBirth, today)) missing.Add(ProfileFields.IdentityPhoto);
        return missing;
    }

    /// <summary>
    /// Số giấy tờ mới phải đúng dạng của loại giấy tờ trong ảnh. Số đã lưu từ trước mà không đổi thì cho qua,
    /// để sửa ô khác không bị chặn; bước kiểm tra hồ sơ vẫn báo số đó chưa hợp lệ.
    /// </summary>
    public static void EnsureIdNumberAllowed(User user, IdentityPhoto? photo, string? newIdNumber)
    {
        var requested = InputRules.NormalizeIdNumber(newIdNumber);
        if (requested is null || requested == InputRules.NormalizeIdNumber(user.IdNumber)
            || IdentityDocuments.IsNumberValid(photo?.DocumentType, requested))
        {
            return;
        }

        throw new DomainException(photo?.DocumentType switch
        {
            IdentityDocuments.CitizenId => "Số CCCD phải gồm 12 chữ số.",
            IdentityDocuments.Passport => "Số hộ chiếu gồm 6–12 chữ và số (VD: B1234567).",
            _ => InputValidationExtensions.IdNumberMessage
        });
    }
}

public sealed class ProfileCompletenessQuery(
    IUserRepository users,
    IIdentityPhotoRepository photos,
    IConfiguration configuration) : IProfileCompletenessQuery
{
    public async Task<IReadOnlyList<string>> ListMissingAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!ProfileCompleteness.IsRequired(configuration)) return [];
        var user = await users.GetByIdAsync(userId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy người dùng.");
        return ProfileCompleteness.Missing(user, await photos.GetAsync(userId, cancellationToken),
            RaceLocalTime.Today(DateTime.UtcNow));
    }
}
