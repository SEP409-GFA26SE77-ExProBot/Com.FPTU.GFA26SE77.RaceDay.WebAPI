using System.Security.Cryptography;
using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Domain;

public enum RfidReaderStatus
{
    Pending = 0,
    Paired = 1,
    Revoked = 2
}

/// <summary>
/// Đầu đọc đã cấp mã ghép. Không lưu model, IP hay cổng, và không có khóa ngoại sang schema event.
/// </summary>
public sealed class RfidReader : AggregateRoot
{
    public const int PairingLifetimeMinutes = 10;
    public const int TokenBytes = 32;

    public string ReaderId { get; private set; } = "";
    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid CheckpointId { get; private set; }
    public RfidReaderStatus Status { get; private set; }
    public byte[]? PairingCodeHash { get; private set; }
    public byte[]? ServiceKeyHash { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? PairedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RfidReader()
    {
    }

    public static RfidReader Issue(
        string readerId,
        Guid eventId,
        Guid distanceId,
        Guid checkpointId,
        byte[] pairingCodeHash,
        DateTime createdAtUtc,
        DateTime expiresAtUtc)
    {
        if (!IsIssuedReaderId(readerId))
        {
            throw new DomainException("Mã đầu đọc không hợp lệ.");
        }

        if (eventId == Guid.Empty || distanceId == Guid.Empty || checkpointId == Guid.Empty)
        {
            throw new DomainException("Tham chiếu checkpoint không hợp lệ.");
        }

        var created = AsUtc(createdAtUtc, "Thời điểm cấp mã không hợp lệ.");
        var expires = AsUtc(expiresAtUtc, "Hạn mã ghép không hợp lệ.");
        if (expires <= created)
        {
            throw new DomainException("Hạn mã ghép không hợp lệ.");
        }

        return new RfidReader
        {
            ReaderId = readerId,
            EventId = eventId,
            DistanceId = distanceId,
            CheckpointId = checkpointId,
            Status = RfidReaderStatus.Pending,
            PairingCodeHash = CopyHash(pairingCodeHash),
            ServiceKeyHash = null,
            ExpiresAtUtc = expires,
            PairedAtUtc = null,
            CreatedAtUtc = created
        };
    }

    public static bool IsIssuedReaderId(string? readerId)
    {
        if (string.IsNullOrWhiteSpace(readerId))
        {
            return false;
        }

        var value = readerId.Trim();
        if (value.Length != 35 || !value.StartsWith("rd-", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 3; index < value.Length; index++)
        {
            if (!Uri.IsHexDigit(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Xóa khóa hiện tại và gắn mã mới. Checkpoint không đổi.</summary>
    public void ReplacePairingCode(byte[] pairingCodeHash, DateTime expiresAtUtc)
    {
        if (Status == RfidReaderStatus.Revoked)
        {
            throw new DomainException("Đầu đọc đã bị thu hồi.");
        }

        var expires = AsUtc(expiresAtUtc, "Hạn mã ghép không hợp lệ.");
        Status = RfidReaderStatus.Pending;
        ServiceKeyHash = null;
        PairingCodeHash = CopyHash(pairingCodeHash);
        ExpiresAtUtc = expires;
        PairedAtUtc = null;
    }

    public void Revoke()
    {
        Status = RfidReaderStatus.Revoked;
        ServiceKeyHash = null;
        PairingCodeHash = null;
    }

    /// <summary>
    /// Cùng điều kiện với UPDATE đổi mã: còn Pending, đúng hash, chưa hết hạn.
    /// Bản PostgreSQL thực hiện điều này trong một câu lệnh.
    /// </summary>
    public bool TryRedeem(ReadOnlySpan<byte> codeHash, ReadOnlySpan<byte> keyHash, DateTime utcNow)
    {
        if (Status != RfidReaderStatus.Pending || PairingCodeHash is null || ExpiresAtUtc <= utcNow)
        {
            return false;
        }

        if (PairingCodeHash.Length != codeHash.Length
            || keyHash.Length != TokenBytes
            || !CryptographicOperations.FixedTimeEquals(PairingCodeHash, codeHash))
        {
            return false;
        }

        Status = RfidReaderStatus.Paired;
        ServiceKeyHash = keyHash.ToArray();
        PairingCodeHash = null;
        PairedAtUtc = AsUtc(utcNow, "Thời điểm ghép không hợp lệ.");
        return true;
    }

    private static byte[] CopyHash(byte[] hash)
    {
        if (hash.Length != TokenBytes)
        {
            throw new DomainException("Mã ghép không hợp lệ.");
        }

        return hash.ToArray();
    }

    private static DateTime AsUtc(DateTime value, string message)
    {
        if (value == default)
        {
            throw new DomainException(message);
        }

        return value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
