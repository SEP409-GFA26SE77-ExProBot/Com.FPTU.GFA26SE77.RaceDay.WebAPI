using RaceDay.Modules.Payment.Domain;

namespace RaceDay.Modules.Payment.Application;

/// <summary>
/// Đơn cha nhóm (RegistrationGroup) hết hạn / bị hủy → đơn con (mỗi VĐV) phải theo cùng trạng thái,
/// nếu không đơn con kẹt Pending và lệch với đơn cha.
/// </summary>
public static class GroupPaymentCascade
{
    public static async Task SyncChildrenAsync(IPaymentRepository payments, PaymentOrder parent, CancellationToken ct)
    {
        if (parent.Purpose != PaymentPurpose.RegistrationGroup
            || parent.ParentPaymentId is not null
            || parent.Status is not (PaymentStatus.Expired or PaymentStatus.Cancelled))
        {
            return;
        }

        foreach (var child in await payments.ListChildrenAsync(parent.Id, ct))
        {
            child.MarkExpiredOrCancelledWithParent(parent.Status);
            payments.Update(child);
        }
    }
}
