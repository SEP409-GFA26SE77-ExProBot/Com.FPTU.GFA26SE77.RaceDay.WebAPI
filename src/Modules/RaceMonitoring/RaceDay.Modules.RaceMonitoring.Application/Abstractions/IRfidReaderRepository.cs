using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Application.Abstractions;

public interface IRfidReaderRepository
{
    Task<RfidReader?> FindByReaderIdAsync(string readerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RfidReader>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> ListReaderIdsAsync(CancellationToken cancellationToken = default);

    void Add(RfidReader reader);

    /// <summary>
    /// Một UPDATE có điều kiện: còn Pending, đúng hash, chưa hết hạn.
    /// Cùng lúc chuyển Paired, ghi hash khóa và xóa hash mã. Trả null khi không có dòng nào khớp.
    /// </summary>
    Task<RfidReaderRedeemed?> RedeemAsync(
        byte[] pairingCodeHash,
        byte[] serviceKeyHash,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}

public sealed record RfidReaderRedeemed(
    Guid Id,
    string ReaderId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId);
