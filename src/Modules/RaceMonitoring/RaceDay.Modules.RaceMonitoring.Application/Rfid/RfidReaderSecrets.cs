using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public static class RfidReaderSecrets
{
    public const string InvalidCodeMessage = "Mã ghép không hợp lệ hoặc đã hết hạn.";

    public static string NewReaderId() => "rd-" + Guid.NewGuid().ToString("N");

    public static string NewToken() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RfidReader.TokenBytes));

    public static byte[] HashToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Thiếu mã hoặc khóa.", nameof(value));
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim()));
    }

    public static bool Matches(byte[]? storedHash, string? presented)
    {
        if (storedHash is null || storedHash.Length == 0 || string.IsNullOrWhiteSpace(presented))
        {
            return false;
        }

        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(presented.Trim()));
        if (actual.Length != storedHash.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actual, storedHash);
    }
}
