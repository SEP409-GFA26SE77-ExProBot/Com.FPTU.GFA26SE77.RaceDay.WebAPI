namespace RaceDay.Modules.Event.Application.Abstractions;

public interface INotificationDispatchStore
{
    Task<bool> HasBeenSentAsync(string dispatchKey, CancellationToken cancellationToken = default);

    Task<HashSet<string>> ListSentKeysAsync(
        IReadOnlyCollection<string> dispatchKeys,
        CancellationToken cancellationToken = default);

    Task RecordSentAsync(
        string dispatchKey,
        Guid? eventId,
        Guid userId,
        string notificationType,
        string channel,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
