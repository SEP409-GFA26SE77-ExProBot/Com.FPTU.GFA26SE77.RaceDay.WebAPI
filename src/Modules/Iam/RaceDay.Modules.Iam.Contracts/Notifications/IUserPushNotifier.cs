using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Iam.Contracts.Notifications;

public interface IUserPushNotifier
{
    bool IsPushConfigured { get; }

    Task<PushDispatchResult> SendToUserAsync(
        Guid userId,
        PushMessage message,
        CancellationToken cancellationToken = default);

    Task<PushDispatchResult> SendToUsersAsync(
        IReadOnlyCollection<Guid> userIds,
        PushMessage message,
        CancellationToken cancellationToken = default);
}

public interface IUserContactQuery
{
    Task<IReadOnlyDictionary<Guid, string>> GetEmailsByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);
}
