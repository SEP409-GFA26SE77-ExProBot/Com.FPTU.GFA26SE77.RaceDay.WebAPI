using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// «Cùng một VĐV» trên một giải: đơn tự đăng ký của cùng chủ tài khoản, hoặc đơn có cùng CCCD (kể cả đơn đăng ký hộ).
/// Đơn đăng ký hộ của các người khác trong cùng nhóm KHÔNG phải anh em của nhau.
/// </summary>
public static class RunnerSiblings
{
    public static async Task<IReadOnlyList<EventRegistration>> ListActiveAsync(
        IEventRegistrationRepository registrations,
        EventRegistration reg,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, EventRegistration>();
        if (!reg.IsProxy)
        {
            foreach (var r in await registrations.ListActiveByUserEventAsync(reg.EventId, reg.UserId, cancellationToken))
            {
                result[r.Id] = r;
            }
        }

        if (!string.IsNullOrEmpty(reg.IdNumberNormalized))
        {
            foreach (var r in await registrations.ListActiveByEventAndIdNumbersAsync(
                         reg.EventId, [reg.IdNumberNormalized], cancellationToken))
            {
                result[r.Id] = r;
            }
        }

        return result.Values.ToList();
    }

    /// <summary>
    /// Đơn đang giữ CCCD trên giải: PendingApproval/Confirmed/Finished, hoặc PendingPayment còn hạn giữ chỗ.
    /// <paramref name="ignore"/> loại các đơn mà luồng gọi tự xử lý (vd. đơn chờ TT của chính chủ TK).
    /// </summary>
    public static bool IsHoldingIdNumber(EventRegistration r, DateTime utcNow)
        => r.Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed or RegistrationStatus.Finished
           || (r.Status == RegistrationStatus.PendingPayment && r.IsSlotHoldActive(utcNow));
}
