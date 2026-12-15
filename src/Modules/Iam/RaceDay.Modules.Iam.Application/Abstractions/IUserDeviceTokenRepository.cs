using RaceDay.Modules.Iam.Domain.Notifications;

namespace RaceDay.Modules.Iam.Application.Abstractions;

public interface IUserDeviceTokenRepository
{
    Task<UserDeviceToken?> GetByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDeviceToken>> ListByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListTokensByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
    Task AddAsync(UserDeviceToken entity, CancellationToken cancellationToken = default);
    Task<int> RemoveByUserAndTokenAsync(Guid userId, string token, CancellationToken cancellationToken = default);
    Task<int> RemoveTokensAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken = default);
}
