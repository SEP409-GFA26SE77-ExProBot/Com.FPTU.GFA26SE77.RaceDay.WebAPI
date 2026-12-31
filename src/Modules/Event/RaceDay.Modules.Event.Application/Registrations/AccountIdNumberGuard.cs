using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Đăng ký cho chính mình: CCCD phải trùng CCCD đã lưu trong hồ sơ tài khoản (nếu hồ sơ có).
/// Tránh 1 tài khoản dùng CCCD khác để lách luật «1 người (1 CCCD) 1 cự ly / giải».
/// </summary>
public static class AccountIdNumberGuard
{
    public const string MismatchMessage =
        "Số CCCD phải trùng với CCCD trong hồ sơ tài khoản của bạn. Muốn đổi, hãy cập nhật ở trang Hồ sơ trước.";

    /// <summary>null = hợp lệ; ngược lại là thông báo lỗi.</summary>
    public static async Task<string?> CheckAsync(
        IUserContactQuery? users,
        Guid userId,
        string? requestedIdNumber,
        CancellationToken cancellationToken)
    {
        if (users is null)
        {
            return null;
        }

        var profile = RunnerIdNumber.Normalize(await users.GetIdNumberAsync(userId, cancellationToken));
        if (profile is null)
        {
            // Hồ sơ chưa có số nên chưa biết loại giấy tờ: áp dụng luật chung, trong đó CMND 9 số bị từ chối.
            return InputRules.IsValidOptionalIdNumber(requestedIdNumber) ? null : InputValidationExtensions.IdNumberMessage;
        }

        return string.Equals(profile, RunnerIdNumber.Normalize(requestedIdNumber), StringComparison.Ordinal)
            ? null
            : MismatchMessage;
    }

    public static async Task EnsureAsync(
        IUserContactQuery? users,
        Guid userId,
        string? requestedIdNumber,
        CancellationToken cancellationToken)
    {
        var error = await CheckAsync(users, userId, requestedIdNumber, cancellationToken);
        if (error is not null)
        {
            throw new DomainException(error);
        }
    }
}
