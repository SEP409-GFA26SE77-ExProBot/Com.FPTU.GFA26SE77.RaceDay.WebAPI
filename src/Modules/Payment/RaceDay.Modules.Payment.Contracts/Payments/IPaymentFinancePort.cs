namespace RaceDay.Modules.Payment.Contracts.Payments;

public interface IPaymentFinancePort
{
    Task<PaymentFinanceInfo?> GetByIdAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<PaymentFinanceInfo?> GetPaidByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Payment đã thu tiền (Paid hoặc Refunded) — dùng reconcile GrossRevenue
    /// (gross giữ nguyên sau hoàn; RefundedTotal riêng).
    /// </summary>
    Task<PaymentFinanceInfo?> GetSettledByRegistrationAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);
    /// <summary>Ghi nhận chuyển khoản thủ công đã xác nhận; không gọi cổng thanh toán.</summary>
    Task RecordManualRefundAsync(Guid paymentId, Guid refundId, decimal refundAmount, string receiptUrl, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentReconcileInfo>> ListByRegistrationsAsync(
        IReadOnlyList<Guid> registrationIds,
        CancellationToken cancellationToken = default);
    Task<PaymentGatewaySyncSummary> SyncPendingOrExpiredWithGatewayAsync(
        IReadOnlyList<Guid>? registrationIds,
        DateTime lookbackFromUtc,
        int maxOrdersToCheck,
        CancellationToken cancellationToken = default);
}

public sealed record PaymentFinanceInfo(
    Guid PaymentId,
    Guid RegistrationId,
    Guid UserId,
    decimal Amount,
    string Currency,
    string Status,
    DateTime? PaidAtUtc,
    Guid? ParentPaymentId = null,
    IReadOnlyList<PaymentFinanceInfo>? GroupItems = null);

public sealed record PaymentReconcileInfo(
    Guid PaymentId,
    Guid RegistrationId,
    Guid UserId,
    long OrderCode,
    decimal Amount,
    string Currency,
    string Status,
    string? PaymentGateway,
    string? TransactionReference,
    DateTime? PaidAtUtc,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    bool HasSucceededChargeTx,
    bool HasSucceededRefundTx);

public sealed record PaymentGatewaySyncSummary(
    bool IsMock,
    int CheckedCount,
    int RecoveredPaidCount,
    int MarkedExpiredCount,
    IReadOnlyList<long> RecoveredOrderCodes);
