using MediatR;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;

namespace RaceDay.Modules.Iam.Application.Users.Queries;

public sealed record IsUserLockedQuery(Guid UserId) : IRequest<bool>;

public sealed class IsUserLockedQueryHandler(IUserRepository users) : IRequestHandler<IsUserLockedQuery, bool>
{
    public async Task<bool> Handle(IsUserLockedQuery request, CancellationToken cancellationToken)
    {
        if (request.UserId == Guid.Empty)
        {
            return false;
        }

        var user = await users.GetByIdAsync(request.UserId, cancellationToken);
        return user?.Status == UserStatus.Locked;
    }
}

public sealed record UserAccessSummaryDto(string Username, bool IsLocked);

public sealed record GetUsersAccessSummaryQuery(IReadOnlyCollection<Guid> UserIds)
    : IRequest<IReadOnlyDictionary<Guid, UserAccessSummaryDto>>;

public sealed class GetUsersAccessSummaryQueryHandler(IUserRepository users)
    : IRequestHandler<GetUsersAccessSummaryQuery, IReadOnlyDictionary<Guid, UserAccessSummaryDto>>
{
    public async Task<IReadOnlyDictionary<Guid, UserAccessSummaryDto>> Handle(
        GetUsersAccessSummaryQuery request,
        CancellationToken cancellationToken)
    {
        var ids = request.UserIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, UserAccessSummaryDto>();
        }

        var summaries = await users.ListAccessSummariesAsync(ids, cancellationToken);
        return summaries.ToDictionary(
            kv => kv.Key,
            kv => new UserAccessSummaryDto(kv.Value.Username, kv.Value.IsLocked));
    }
}
