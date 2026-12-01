using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Application.TimingReads;

/// <summary>
/// Có dòng registry thì chỉ khóa của đúng dòng và chỉ khi đã ghép.
/// Không có dòng nhưng reader nằm trong cấu hình demo thì dùng khóa chung Phase 1.
/// </summary>
public sealed class RfidGatewayAccess(RfidGatewayOptions options, IRfidReaderRepository readers)
{
    public async Task<bool> AllowsAsync(
        string? readerId,
        string? providedKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(readerId) || string.IsNullOrWhiteSpace(providedKey))
        {
            return false;
        }

        var key = readerId.Trim();
        var row = await readers.FindByReaderIdAsync(key, cancellationToken);
        if (row is not null)
        {
            return row.Status == RfidReaderStatus.Paired
                && RfidReaderSecrets.Matches(row.ServiceKeyHash, providedKey);
        }

        var configured = options.Readers.Count(reader =>
            string.Equals(reader.ReaderId?.Trim(), key, StringComparison.OrdinalIgnoreCase)
            && reader.EventId != Guid.Empty
            && reader.CheckpointId != Guid.Empty);
        if (configured != 1)
        {
            return false;
        }

        return RfidGatewayAuthenticator.IsValid(providedKey, options.ServiceKey);
    }
}
