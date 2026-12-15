using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Registrations;

public enum RegistrationGroupStatus
{
    PendingPayment = 0,
    Paid = 1,
    Cancelled = 2,
    /// <summary>Nhóm đã trả tiền nhưng có người không khôi phục được (thanh toán muộn, hết chỗ) → chờ hoàn tiền phần đó.</summary>
    PartiallyRefunded = 3
}

/// <summary>
/// Đăng ký nhóm: 1 tài khoản (chủ nhóm) đăng ký nhiều VĐV cùng lúc và thanh toán 1 lần.
/// Mỗi VĐV vẫn là 1 <see cref="EventRegistration"/> riêng (GroupId trỏ về đây).
/// </summary>
public sealed class RegistrationGroup : AggregateRoot
{
    public const int MinMembers = 2;
    public const int MaxMembers = 10;

    public Guid EventId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public RegistrationGroupStatus Status { get; private set; } = RegistrationGroupStatus.PendingPayment;
    public int MemberCount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Currency { get; private set; } = "VND";
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private RegistrationGroup()
    {
    }

    public static RegistrationGroup Create(Guid eventId, Guid ownerUserId, int memberCount)
    {
        if (eventId == Guid.Empty || ownerUserId == Guid.Empty)
        {
            throw new DomainException("Tham chiếu nhóm đăng ký không hợp lệ.");
        }

        if (memberCount is < MinMembers or > MaxMembers)
        {
            throw new DomainException($"Nhóm đăng ký cần từ {MinMembers} đến {MaxMembers} người.");
        }

        var now = DateTime.UtcNow;
        return new RegistrationGroup
        {
            EventId = eventId,
            OwnerUserId = ownerUserId,
            MemberCount = memberCount,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void SetTotal(decimal totalAmount, string currency)
    {
        if (totalAmount < 0)
        {
            throw new DomainException("Tổng tiền nhóm không hợp lệ.");
        }

        TotalAmount = totalAmount;
        Currency = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void MarkPaid()
    {
        if (Status is RegistrationGroupStatus.Paid or RegistrationGroupStatus.PartiallyRefunded)
        {
            return;
        }

        Status = RegistrationGroupStatus.Paid;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Một người trong nhóm đã trả tiền nhưng phải hoàn (không giữ/khôi phục được chỗ).</summary>
    public void MarkPartiallyRefunded()
    {
        if (Status == RegistrationGroupStatus.PartiallyRefunded)
        {
            return;
        }

        Status = RegistrationGroupStatus.PartiallyRefunded;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public bool IsPaidAny => Status is RegistrationGroupStatus.Paid or RegistrationGroupStatus.PartiallyRefunded;

    public void MarkCancelledAfterRefund()
    {
        Status = RegistrationGroupStatus.Cancelled;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Cancel()
    {
        if (IsPaidAny)
        {
            throw new DomainException("Nhóm đã thanh toán, không thể hủy.");
        }

        Status = RegistrationGroupStatus.Cancelled;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
