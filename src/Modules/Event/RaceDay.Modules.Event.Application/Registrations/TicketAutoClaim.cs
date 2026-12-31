using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Đưa vé đăng ký hộ vào thẳng tài khoản của VĐV khi email nhận vé đã có tài khoản, không chờ VĐV mở link trong email.
/// Điều kiện giống bước nhận vé bằng link: tài khoản đang hoạt động và đã xác thực đúng email đó.
/// </summary>
public static class TicketAutoClaim
{
    /// <summary>Tìm tài khoản theo email nhận vé rồi gắn vé. Trả false khi chưa có tài khoản hợp lệ; vé giữ nguyên, VĐV vẫn nhận bằng link.</summary>
    public static async Task<bool> TryClaimAsync(EventRegistration reg, IUserRepository? accounts,
        IEventRegistrationRepository registrations, DateTime now, CancellationToken cancellationToken)
        => accounts is not null && IsWaiting(reg)
            && await TryClaimAsync(reg, await accounts.GetByEmailAsync(reg.RecipientEmailNormalized!, cancellationToken),
                registrations, now, cancellationToken);

    public static async Task<bool> TryClaimAsync(EventRegistration reg, User? account,
        IEventRegistrationRepository registrations, DateTime now, CancellationToken cancellationToken)
    {
        if (!IsWaiting(reg) || account is not { EmailVerified: true, Status: UserStatus.Active }
            || TicketClaimPolicy.Normalize(account.Email) != reg.RecipientEmailNormalized)
            return false;

        // Mỗi tài khoản một vé trên một giải (unique index EventId + ParticipantUserId): đã có vé thì để lại cho BTC xử lý.
        var tickets = await registrations.ListByRunnerAsync(account.Id, cancellationToken);
        if (tickets.Any(x => x.Id != reg.Id && x.EventId == reg.EventId && x.IsHeldByRunner
            && x.Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed or RegistrationStatus.Finished))
            return false;

        reg.ClaimTicket(account.Id, now);
        return true;
    }

    private static bool IsWaiting(EventRegistration reg)
        => reg is { RequiresTicketClaim: true, IsProxy: true, ParticipantUserId: null, TicketSuspended: false, CanReceiveTicket: true }
            && !string.IsNullOrWhiteSpace(reg.RecipientEmailNormalized);
}

/// <summary>
/// Gắn các vé đăng ký hộ đang chờ có đúng email của tài khoản: vé thanh toán trước khi VĐV tạo tài khoản, hoặc vé bị kẹt từ trước.
/// </summary>
public interface IWaitingTicketClaimer
{
    Task ClaimMineAsync(Guid userId, CancellationToken cancellationToken = default);
}
