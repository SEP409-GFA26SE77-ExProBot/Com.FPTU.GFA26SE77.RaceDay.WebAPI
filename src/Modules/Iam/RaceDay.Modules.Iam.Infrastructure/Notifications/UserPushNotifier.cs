using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Modules.Iam.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Iam.Infrastructure.Notifications;

public sealed class UserPushNotifier(
    IUserDeviceTokenRepository tokens,
    IPushNotificationSender sender,
    ILogger<UserPushNotifier> logger) : IUserPushNotifier
{
    public bool IsPushConfigured => sender.IsConfigured;

    public Task<PushDispatchResult> SendToUserAsync(
        Guid userId,
        PushMessage message,
        CancellationToken cancellationToken = default) =>
        SendToUsersAsync([userId], message, cancellationToken);

    public async Task<PushDispatchResult> SendToUsersAsync(
        IReadOnlyCollection<Guid> userIds,
        PushMessage message,
        CancellationToken cancellationToken = default)
    {
        var distinctUsers = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctUsers.Count == 0)
        {
            return new PushDispatchResult(0, 0, []);
        }

        var deviceTokens = await tokens.ListTokensByUserIdsAsync(distinctUsers, cancellationToken);
        if (deviceTokens.Count == 0)
        {
            return new PushDispatchResult(0, 0, []);
        }

        var result = await sender.SendToTokensAsync(deviceTokens, message, cancellationToken);
        if (result.InvalidTokens.Count > 0)
        {
            try
            {
                await tokens.RemoveTokensAsync(result.InvalidTokens, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed pruning {Count} invalid FCM tokens.", result.InvalidTokens.Count);
            }
        }

        return result;
    }
}

public sealed class UserContactQuery(IamDbContext db) : IUserContactQuery
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetEmailsByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id) && !string.IsNullOrEmpty(u.Email))
            .ToDictionaryAsync(u => u.Id, u => u.Email, cancellationToken);
    }

    public async Task<string?> GetIdNumberAsync(Guid userId, CancellationToken cancellationToken = default)
        => await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.IdNumber)
            .FirstOrDefaultAsync(cancellationToken);
}
