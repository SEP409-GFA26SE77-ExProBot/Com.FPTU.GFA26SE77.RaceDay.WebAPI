using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Abstractions;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Application.Refunds;

internal static class RefundPaymentScope
{
    internal static IReadOnlyList<PaymentFinanceInfo> Items(PaymentFinanceInfo payment)
        => payment.GroupItems ?? [payment];

    internal static async Task<bool> HasOpenAsync(
        IRefundRequestRepository refunds, PaymentFinanceInfo payment, CancellationToken ct, Guid? exceptPaymentId = null)
    {
        var ids = Items(payment).Select(x => x.PaymentId).Append(payment.PaymentId);
        if (payment.ParentPaymentId is { } parentId) ids = ids.Append(parentId);
        foreach (var id in ids.Distinct().Where(id => id != exceptPaymentId))
        {
            if (await refunds.HasOpenForPaymentAsync(id, ct)) return true;
        }
        return false;
    }

    internal static async Task<IReadOnlyList<RegistrationFinanceInfo>> RegistrationsAsync(
        PaymentFinanceInfo payment, IEventFinanceQuery events, CancellationToken ct)
    {
        var items = Items(payment);
        if (items.Count == 0 || items.Sum(x => x.Amount) != payment.Amount)
            throw new DomainException("Không tìm thấy đầy đủ giao dịch thành viên của nhóm.");
        var registrations = new List<RegistrationFinanceInfo>();
        foreach (var item in items)
        {
            if (item.UserId != payment.UserId || !string.Equals(item.Status, "Paid", StringComparison.OrdinalIgnoreCase))
                throw new DomainException("Chỉ hoàn cả nhóm khi tất cả vé vẫn còn thanh toán và chưa hoàn tiền.");
            registrations.Add(await events.GetRegistrationAsync(item.RegistrationId, ct)
                ?? throw new DomainException("Không tìm thấy đăng ký."));
        }
        if (registrations.Select(x => x.EventId).Distinct().Count() != 1)
            throw new DomainException("Các vé trong nhóm không cùng giải.");
        return registrations;
    }

    internal static async Task CancelAsync(
        PaymentFinanceInfo payment, IRegistrationCapacityPort capacity, CancellationToken ct)
    {
        foreach (var item in Items(payment))
            await capacity.CancelForRefundAsync(item.RegistrationId, ct);
    }
}
