using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Persistence;

namespace RaceDay.Modules.Payment.Infrastructure.Finance;

public sealed class PaymentHistoryQuery(PaymentDbContext db) : IPaymentHistoryQuery
{
    public async Task<PaymentHistoryPage> ReadAsync(IReadOnlyList<Guid> registrationIds, DateTime fromUtc,
        DateTime toUtcExclusive, int page, int pageSize, CancellationToken ct)
    {
        if (registrationIds.Count == 0) return new([], 0);
        var ids = registrationIds.ToArray();
        var orders = db.PaymentOrders.AsNoTracking().Where(p => p.Purpose == PaymentPurpose.Registration
            && p.RegistrationId.HasValue && ids.Contains(p.RegistrationId.Value));
        // Match the revenue chart: one receipt per settled order, even after a refund.
        var charges = orders.Where(p => (p.Status == PaymentStatus.Paid || p.Status == PaymentStatus.Refunded)
                && p.PaidAtUtc >= fromUtc && p.PaidAtUtc < toUtcExclusive)
            .Select(p => new { p.Id, PaymentId = p.Id, RegistrationId = p.RegistrationId!.Value, p.UserId,
                Type = "charge", p.Amount, p.Currency, OccurredAtUtc = p.PaidAtUtc!.Value,
                Reference = p.TransactionReference,
                RawResponseJson = p.Transactions.Where(t => t.TransactionType == "charge" && t.Status == PaymentTransactionStatus.Succeeded)
                    .OrderByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Id)
                    .Select(t => t.RawResponseJson).FirstOrDefault() });
        var refunds = from t in db.PaymentTransactions.AsNoTracking()
                      join p in orders on t.PaymentId equals p.Id
                      where t.TransactionType == "refund" && t.Status == PaymentTransactionStatus.Succeeded
                          && t.CreatedAtUtc >= fromUtc && t.CreatedAtUtc < toUtcExclusive
                      select new { t.Id, PaymentId = p.Id, RegistrationId = p.RegistrationId!.Value, p.UserId,
                          Type = "refund", t.Amount, p.Currency, OccurredAtUtc = t.CreatedAtUtc,
                          Reference = t.GatewayTransactionId, t.RawResponseJson };
        var query = charges.Concat(refunds);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.OccurredAtUtc).ThenBy(x => x.Id).ThenBy(x => x.Type)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(rows.Select(x => new PaymentHistoryItem(x.Id, x.PaymentId, x.RegistrationId, x.UserId,
            x.Type, x.Amount, x.Currency, x.OccurredAtUtc, x.Reference, ReadPayOsDescription(x.RawResponseJson))).ToArray(), total);
    }

    private static string? ReadPayOsDescription(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(rawJson);
            var data = document.RootElement;
            if (data.ValueKind != JsonValueKind.Object) return null;
            if (data.TryGetProperty("data", out var payload)) data = payload;
            if (data.ValueKind != JsonValueKind.Object) return null;
            var description = Description(data);
            if (description is not null) return description;
            // Polling payment links and payout responses carry descriptions per transaction.
            if (!data.TryGetProperty("transactions", out var transactions) || transactions.ValueKind != JsonValueKind.Array)
                return null;
            var descriptions = transactions.EnumerateArray().Select(Description)
                .Where(x => x is not null).Distinct().ToArray();
            return descriptions.Length == 0 ? null : string.Join("; ", descriptions);
        }
        catch (JsonException)
        {
            return null;
        }

        static string? Description(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty("description", out var value) || value.ValueKind != JsonValueKind.String)
                return null;
            var text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }
}
