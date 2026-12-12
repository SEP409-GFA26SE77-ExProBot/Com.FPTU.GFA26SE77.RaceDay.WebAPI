using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Notifications;

public sealed class NotificationDispatch : Entity
{
    public string DispatchKey { get; private set; } = string.Empty;
    public Guid? EventId { get; private set; }
    public Guid UserId { get; private set; }
    public string NotificationType { get; private set; } = string.Empty;
    public string Channel { get; private set; } = string.Empty;
    public DateTime SentAtUtc { get; private set; }

    private NotificationDispatch()
    {
    }

    public static NotificationDispatch Create(
        string dispatchKey,
        Guid? eventId,
        Guid userId,
        string notificationType,
        string channel,
        DateTime sentAtUtc)
    {
        if (string.IsNullOrWhiteSpace(dispatchKey))
        {
            throw new DomainException("DispatchKey không được rỗng.");
        }

        return new NotificationDispatch
        {
            Id = Guid.NewGuid(),
            DispatchKey = dispatchKey.Trim(),
            EventId = eventId,
            UserId = userId,
            NotificationType = notificationType,
            Channel = channel,
            SentAtUtc = sentAtUtc
        };
    }
}
