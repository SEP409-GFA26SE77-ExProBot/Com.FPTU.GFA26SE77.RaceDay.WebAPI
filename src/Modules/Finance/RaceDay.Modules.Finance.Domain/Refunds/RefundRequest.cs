using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Domain.Refunds;

public enum RefundRequestStatus
{
    Requested = 0,
    Processing = 1,
    Refunded = 2,
    Rejected = 3,
    Approved = 4
}

public sealed class RefundRequest : AggregateRoot
{
    public Guid PaymentId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid UserId { get; private set; }
    public decimal PaidAmount { get; private set; }
    public decimal RefundAmount { get; private set; }
    public decimal RefundPercent { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public RefundRequestStatus Status { get; private set; } = RefundRequestStatus.Requested;
    public string? RejectReason { get; private set; }
    public bool AutoFromOrganizerReject { get; private set; }
    /// <summary>Khiếu nại lỗi hệ thống — chờ Manager/Admin duyệt rồi mới hoàn 100%.</summary>
    public bool IsSystemErrorClaim { get; private set; }
    public string? BankName { get; private set; }
    public string? AccountNumber { get; private set; }
    public string? AccountHolderName { get; private set; }
    public string? Bin { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTime? ApprovedAtUtc { get; private set; }
    public Guid? TransferredBy { get; private set; }
    public DateTime? TransferredAtUtc { get; private set; }
    public string? ReceiptUrl { get; private set; }
    public bool HasBankAccount => !string.IsNullOrWhiteSpace(BankName)
        && !string.IsNullOrWhiteSpace(AccountNumber) && !string.IsNullOrWhiteSpace(AccountHolderName);
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private RefundRequest()
    {
    }

    public static RefundRequest Create(
        Guid paymentId,
        Guid registrationId,
        Guid eventId,
        Guid userId,
        decimal paidAmount,
        decimal refundAmount,
        decimal refundPercent,
        string reason,
        bool autoFromOrganizerReject = false,
        bool isSystemErrorClaim = false)
    {
        if (paymentId == Guid.Empty || registrationId == Guid.Empty)
        {
            throw new DomainException("Payment/Registration không hợp lệ.");
        }

        if (paidAmount <= 0 || refundAmount <= 0 || refundAmount > paidAmount)
        {
            throw new DomainException("Số tiền hoàn không hợp lệ (phải dựa trên số đã thanh toán).");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("Cần lý do hoàn tiền.");
        }

        var now = DateTime.UtcNow;
        return new RefundRequest
        {
            PaymentId = paymentId,
            RegistrationId = registrationId,
            EventId = eventId,
            UserId = userId,
            PaidAmount = paidAmount,
            RefundAmount = refundAmount,
            RefundPercent = refundPercent,
            Reason = reason.Trim(),
            Status = RefundRequestStatus.Requested,
            AutoFromOrganizerReject = autoFromOrganizerReject,
            IsSystemErrorClaim = isSystemErrorClaim,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void SetBankAccount(string bankName, string accountNumber, string accountHolderName, string? bin = null)
    {
        EnsurePending();
        var bank = bankName?.Trim();
        var number = accountNumber?.Trim();
        var holder = accountHolderName?.Trim();
        var cleanBin = string.IsNullOrWhiteSpace(bin) ? null : bin.Trim();
        if (string.IsNullOrWhiteSpace(bank) || bank.Length > 120
            || string.IsNullOrWhiteSpace(number) || number.Length > 50 || !number.All(char.IsAsciiDigit)
            || string.IsNullOrWhiteSpace(holder) || holder.Length > 120
            || (cleanBin is not null && (cleanBin.Length != 6 || !cleanBin.All(char.IsAsciiDigit))))
            throw new DomainException("Cần ngân hàng, số tài khoản chỉ gồm chữ số (tối đa 50) và tên chủ tài khoản (tối đa 120 ký tự).");
        BankName = bank;
        AccountNumber = number;
        AccountHolderName = holder;
        Bin = cleanBin;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Approve(Guid managerId)
    {
        EnsurePending();
        if (!HasBankAccount)
            throw new DomainException("Runner cần bổ sung tài khoản nhận hoàn trước khi duyệt.");
        Status = RefundRequestStatus.Approved;
        ApprovedBy = managerId;
        ApprovedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void ConfirmTransfer(Guid managerId, string receiptUrl)
    {
        if (Status != RefundRequestStatus.Approved)
            throw new DomainException("Chỉ xác nhận chuyển khoản cho yêu cầu đã duyệt.");
        var receipt = receiptUrl?.Trim();
        if (string.IsNullOrWhiteSpace(receipt) || receipt.Length > 2000
            || !Uri.TryCreate(receipt, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new DomainException("Cần URL biên nhận HTTP/HTTPS hợp lệ (tối đa 2000 ký tự).");
        ReceiptUrl = receipt;
        TransferredBy = managerId;
        TransferredAtUtc = DateTime.UtcNow;
        Status = RefundRequestStatus.Refunded;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void EnsurePending()
    {
        if (Status != RefundRequestStatus.Requested)
        {
            throw new DomainException("Khiếu nại này không còn ở trạng thái chờ duyệt.");
        }
    }

    public void Reject(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("Cần lý do từ chối hoàn.");
        }

        EnsurePending();

        Status = RefundRequestStatus.Rejected;
        RejectReason = reason.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
