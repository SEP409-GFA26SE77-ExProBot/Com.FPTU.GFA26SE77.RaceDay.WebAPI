using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Notifications;

public sealed class UserNotification : Entity
{
    public Guid UserId { get; private set; }
    public Guid? EventId { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string? ClickUrl { get; private set; }
    public bool IsRead { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private UserNotification()
    {
    }

    public static UserNotification Create(
        Guid userId,
        Guid? eventId,
        string category,
        string title,
        string body,
        string? clickUrl,
        DateTime createdAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("UserId không hợp lệ.");
        }

        return new UserNotification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EventId = eventId,
            Category = TrimTo(category, 60, "general"),
            Title = TrimTo(title, 200, "Thông báo RaceDay"),
            Body = TrimTo(body, 500, string.Empty),
            ClickUrl = string.IsNullOrWhiteSpace(clickUrl) ? null : TrimTo(clickUrl, 300, "/"),
            IsRead = false,
            ReadAtUtc = null,
            CreatedAtUtc = createdAtUtc
        };
    }

    private static string TrimTo(string? value, int maxLen, string fallback)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return fallback;
        }

        return trimmed.Length <= maxLen ? trimmed : trimmed[..maxLen];
    }
}
