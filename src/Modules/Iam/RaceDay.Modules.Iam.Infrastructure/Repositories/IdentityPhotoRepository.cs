using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Infrastructure.Persistence;

namespace RaceDay.Modules.Iam.Infrastructure.Repositories;

public sealed class IdentityPhotoRepository(IamDbContext db) : IIdentityPhotoRepository
{
    public Task<IdentityPhoto?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
        => db.IdentityPhotos.FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> ListUserIdsWithPhotoAsync(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
        => (await db.IdentityPhotos.AsNoTracking().Where(x => userIds.Contains(x.UserId))
            .Select(x => x.UserId).ToListAsync(cancellationToken)).ToHashSet();

    public void Add(IdentityPhoto photo) => db.IdentityPhotos.Add(photo);

    public void Remove(IdentityPhoto photo) => db.IdentityPhotos.Remove(photo);
}
