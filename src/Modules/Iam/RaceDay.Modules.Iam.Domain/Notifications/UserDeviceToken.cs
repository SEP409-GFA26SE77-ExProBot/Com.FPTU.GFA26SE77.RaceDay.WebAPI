using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Domain.Notifications;

public sealed class UserDeviceToken : Entity
{
    private static readonly HashSet<string> AllowedPlatforms =
        new(StringComparer.OrdinalIgnoreCase) { "web", "android", "ios" };

    public Guid UserId { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public string Platform { get; private set; } = "web";
    public string? DeviceLabel { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; }

    private UserDeviceToken()
    {
    }

    public static UserDeviceToken Create(
        Guid userId,
        string token,
        string platform,
        string? deviceLabel,
        DateTime nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("UserId không hợp lệ.");
        }

        var normalizedToken = NormalizeToken(token);
        var normalizedPlatform = NormalizePlatform(platform);
        var normalizedLabel = NormalizeLabel(deviceLabel);

        return new UserDeviceToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Token = normalizedToken,
            Platform = normalizedPlatform,
            DeviceLabel = normalizedLabel,
            CreatedAtUtc = nowUtc,
            LastSeenAtUtc = nowUtc
        };
    }

    public void Reassign(Guid userId, string platform, string? deviceLabel, DateTime nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("UserId không hợp lệ.");
        }

        UserId = userId;
        Platform = NormalizePlatform(platform);
        if (!string.IsNullOrWhiteSpace(deviceLabel))
        {
            DeviceLabel = NormalizeLabel(deviceLabel);
        }

        LastSeenAtUtc = nowUtc;
    }

    private static string NormalizeToken(string token)
    {
        var trimmed = token?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 512)
        {
            throw new DomainException("FCM device token không hợp lệ.");
        }

        return trimmed;
    }

    private static string NormalizePlatform(string? platform)
    {
        var value = string.IsNullOrWhiteSpace(platform) ? "web" : platform.Trim().ToLowerInvariant();
        if (!AllowedPlatforms.Contains(value))
        {
            throw new DomainException("Platform phải là 'web', 'android' hoặc 'ios'.");
        }

        return value;
    }

    private static string? NormalizeLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return null;
        }

        var trimmed = label.Trim();
        return trimmed.Length <= 120 ? trimmed : trimmed[..120];
    }
}
