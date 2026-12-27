using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Infrastructure.Persistence;
using RaceDay.Shared.Infrastructure.Persistence.Ef;

namespace RaceDay.Modules.Iam.Infrastructure.Repositories;

public sealed class UserRepository(IamDbContext dbContext)
    : EfRepository<User, IamDbContext>(dbContext), IUserRepository
{
    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return Set.Include(x => x.Profile)
            .FirstOrDefaultAsync(x => x.Email == normalized, cancellationToken);
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        var normalized = username.Trim().ToLowerInvariant();
        return Set.Include(x => x.Profile)
            .FirstOrDefaultAsync(x => x.Username == normalized, cancellationToken);
    }

    public Task<User?> GetByIdWithProfileAsync(Guid id, CancellationToken cancellationToken = default)
        => Set.Include(x => x.Profile).FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task FillMissingProfileAsync(Guid id, ClaimedRunnerProfile profile, CancellationToken cancellationToken = default)
    {
        var email = profile.Email.Trim().ToLowerInvariant();
        var phone = string.IsNullOrWhiteSpace(profile.Phone) ? null : profile.Phone.Trim();
        var identity = string.IsNullOrWhiteSpace(profile.IdNumber) ? null : profile.IdNumber.Trim().ToUpperInvariant();
        var gender = Enum.TryParse<Gender>(profile.Gender, true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : Gender.Unknown;
        var now = DateTime.UtcNow;

        // Conditional setters preserve edits committed by another request while the ticket was being accepted.
        await Set.Where(x => x.Id == id && x.Email == email && x.EmailVerified && x.Status == UserStatus.Active
            && (string.IsNullOrWhiteSpace(x.FullName)
                || (!x.CreatedFromTicketClaim && string.IsNullOrWhiteSpace(x.Phone) && phone != null)
                || (x.DateOfBirth == null && profile.DateOfBirth != null)
                || (x.Gender == Gender.Unknown && gender != Gender.Unknown)
                || (string.IsNullOrWhiteSpace(x.IdNumber) && identity != null)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.FullName, x => string.IsNullOrWhiteSpace(x.FullName) ? profile.FullName : x.FullName)
                .SetProperty(x => x.Phone, x => !x.CreatedFromTicketClaim && string.IsNullOrWhiteSpace(x.Phone) ? phone : x.Phone)
                .SetProperty(x => x.DateOfBirth, x => x.DateOfBirth ?? profile.DateOfBirth)
                .SetProperty(x => x.Gender, x => x.Gender == Gender.Unknown ? gender : x.Gender)
                .SetProperty(x => x.IdNumber, x => string.IsNullOrWhiteSpace(x.IdNumber) ? identity : x.IdNumber)
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);

        var tracked = Set.Local.FirstOrDefault(x => x.Id == id);
        if (tracked is not null)
            await DbContext.Entry(tracked).ReloadAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<User> Items, int Total)> ListAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = Set.AsNoTracking().Include(x => x.Profile).OrderBy(x => x.FullName);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyDictionary<Guid, (string Username, bool IsLocked)>> ListAccessSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, (string Username, bool IsLocked)>();
        }

        var rows = await Set.AsNoTracking()
            .Where(x => userIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Username, IsLocked = x.Status == UserStatus.Locked })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(x => x.Id, x => (x.Username, x.IsLocked));
    }
}
