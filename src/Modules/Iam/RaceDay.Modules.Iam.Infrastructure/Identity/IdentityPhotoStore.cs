using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Infrastructure.Identity;

/// <summary>
/// Mã hóa ảnh giấy tờ bằng AES-256-GCM rồi mới gửi sang kho riêng tư, nên có quyền đọc bucket cũng không mở được ảnh.
/// File gồm: 1 byte phiên bản, 12 byte nonce, 16 byte tag, phần đã mã hóa. Tên file được ký kèm nên không tráo file được.
/// Mất khóa Iam:IdentityPhoto:EncryptionKey là mất toàn bộ ảnh: phải sao lưu khóa ngoài máy chủ.
/// </summary>
public sealed class IdentityPhotoStore(IConfiguration configuration, IPrivateByteStorage storage,
    ILogger<IdentityPhotoStore> logger) : IIdentityPhotoStore
{
    public const string KeySetting = "Iam:IdentityPhoto:EncryptionKey";
    public const string UnavailableCode = "IDENTITY_PHOTO_UNAVAILABLE";
    private const byte Version = 1;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 1 + NonceSize + TagSize;

    public async Task<string> SaveAsync(byte[] jpeg, CancellationToken cancellationToken = default)
    {
        var storageKey = $"identity-photos/{Guid.NewGuid():N}";
        return await RunAsync("Hệ thống chưa lưu được ảnh giấy tờ. Vui lòng thử lại sau.", async () =>
        {
            await storage.PutAsync(storageKey, Encrypt(jpeg, storageKey), "application/octet-stream", cancellationToken);
            return storageKey;
        }, cancellationToken);
    }

    public Task<byte[]?> ReadAsync(string storageKey, CancellationToken cancellationToken = default)
        => RunAsync("Chưa mở được ảnh giấy tờ. Vui lòng thử lại sau.", async () =>
            await storage.ReadAsync(storageKey, cancellationToken) is { } file ? Decrypt(file, storageKey) : null, cancellationToken);

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
        => RunAsync("Chưa xóa được ảnh giấy tờ. Vui lòng thử lại sau.", async () =>
        {
            await storage.DeleteAsync(storageKey, cancellationToken);
            return true;
        }, cancellationToken);

    /// <summary>Lỗi kho hoặc thiếu cấu hình: người dùng thấy câu dễ hiểu, nguyên nhân nằm trong log.</summary>
    private async Task<T> RunAsync<T>(string failedMessage, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Identity photo storage failed");
            throw new DomainException(failedMessage, UnavailableCode);
        }
    }

    private byte[] Encrypt(byte[] plain, string storageKey)
    {
        var file = new byte[HeaderSize + plain.Length];
        file[0] = Version;
        var nonce = file.AsSpan(1, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(EncryptionKey(), TagSize);
        aes.Encrypt(nonce, plain, file.AsSpan(HeaderSize), file.AsSpan(1 + NonceSize, TagSize), Encoding.UTF8.GetBytes(storageKey));
        return file;
    }

    private byte[] Decrypt(byte[] file, string storageKey)
    {
        if (file.Length <= HeaderSize || file[0] != Version)
            throw new CryptographicException("Unknown identity photo format.");
        var plain = new byte[file.Length - HeaderSize];
        using var aes = new AesGcm(EncryptionKey(), TagSize);
        aes.Decrypt(file.AsSpan(1, NonceSize), file.AsSpan(HeaderSize), file.AsSpan(1 + NonceSize, TagSize), plain,
            Encoding.UTF8.GetBytes(storageKey));
        return plain;
    }

    private byte[] EncryptionKey()
    {
        var bytes = new byte[32];
        return Convert.TryFromBase64String(configuration[KeySetting] ?? "", bytes, out var written) && written == bytes.Length
            ? bytes
            : throw new InvalidOperationException(
                "Iam__IdentityPhoto__EncryptionKey is missing or is not 32 bytes in base64 (create one with: openssl rand -base64 32).");
    }
}
