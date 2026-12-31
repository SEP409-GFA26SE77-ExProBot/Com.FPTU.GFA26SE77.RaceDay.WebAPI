using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Hồ sơ phải đủ thông tin và có ảnh giấy tờ trước khi đăng ký giải hoặc lấy mã QR check-in.
/// Câu lỗi nêu rõ mục còn thiếu để bản web, app cũ chưa có ô tải ảnh cũng hiện được câu dễ hiểu.
/// </summary>
public static class ProfileCompletenessGuard
{
    public const string Code = "PROFILE_INCOMPLETE";

    /// <param name="purpose">Việc bị chặn, viết tiếp sau chữ «trước khi».</param>
    public static async Task EnsureAsync(IProfileCompletenessQuery? profiles, Guid userId, string purpose,
        CancellationToken cancellationToken)
    {
        if (profiles is null) return;
        var missing = await profiles.ListMissingAsync(userId, cancellationToken);
        if (missing.Count > 0)
        {
            throw new DomainException(
                $"Hồ sơ của bạn còn thiếu: {ProfileFields.Labels(missing)}. Hãy hoàn thiện hồ sơ trước khi {purpose}.", Code);
        }
    }
}
