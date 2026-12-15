using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Notifications;
using RaceDay.Modules.Iam.Infrastructure.Persistence;

namespace RaceDay.Modules.Iam.Infrastructure.Repositories;

public sealed class UserDeviceTokenRepository(IamDbContext db) : IUserDeviceTokenRepository
{
    public Task<UserDeviceToken?> GetByTokenAsync(string token, CancellationToken cancellationToken = default) =>
        db.UserDeviceTokens.FirstOrDefaultAsync(x => x.Token == token, cancellationToken);

    public async Task<IReadOnlyList<UserDeviceToken>> ListByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.UserDeviceTokens
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.LastSeenAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListTokensByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        return await db.UserDeviceTokens
            .AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .Select(x => x.Token)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(UserDeviceToken entity, CancellationToken cancellationToken = default) =>
        await db.UserDeviceTokens.AddAsync(entity, cancellationToken);

    public Task<int> RemoveByUserAndTokenAsync(Guid userId, string token, CancellationToken cancellationToken = default) =>
        db.UserDeviceTokens
            .Where(x => x.UserId == userId && x.Token == token)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<int> RemoveTokensAsync(
        IReadOnlyCollection<string> tokens,
        CancellationToken cancellationToken = default)
    {
        if (tokens.Count == 0)
        {
            return 0;
        }

        return await db.UserDeviceTokens
            .Where(x => tokens.Contains(x.Token))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
