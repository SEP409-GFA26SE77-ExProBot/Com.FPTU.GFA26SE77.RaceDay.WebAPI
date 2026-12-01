namespace RaceDay.Modules.Payment.Contracts.Payments;

public sealed record PaymentHistoryItem(Guid Id, Guid PaymentId, Guid RegistrationId, Guid UserId,
    string Type, decimal Amount, string Currency, DateTime OccurredAtUtc, string? Reference, string? Description = null);
public sealed record PaymentHistoryPage(IReadOnlyList<PaymentHistoryItem> Items, int TotalCount);

public interface IPaymentHistoryQuery
{
    Task<PaymentHistoryPage> ReadAsync(IReadOnlyList<Guid> registrationIds, DateTime fromUtc,
        DateTime toUtcExclusive, int page, int pageSize, CancellationToken ct);
}
