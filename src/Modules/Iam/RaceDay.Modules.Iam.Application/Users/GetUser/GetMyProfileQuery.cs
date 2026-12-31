using MediatR;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Application.Users.GetUser;

public sealed record GetMyProfileQuery : IRequest<UserDto>;

public sealed class GetMyProfileQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    IRoleRepository roles,
    IClaimedRunnerProfileQuery claimedProfiles,
    IIdentityPhotoRepository? photos = null,
    IConfiguration? configuration = null) : IRequestHandler<GetMyProfileQuery, UserDto>
{
    public async Task<UserDto> Handle(GetMyProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId
            ?? throw new DomainException("Bạn cần đăng nhập.");

        var claimedProfile = await claimedProfiles.GetAsync(userId, cancellationToken);
        if (claimedProfile is not null)
            await users.FillMissingProfileAsync(userId, claimedProfile, cancellationToken);

        var user = await users.GetByIdWithProfileAsync(userId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy người dùng.");
        var role = await roles.GetByIdAsync(user.RoleId, cancellationToken);
        var photo = photos is null ? null : await photos.GetAsync(userId, cancellationToken);
        return UserDtoMapper.ToOwnDto(user, role?.RoleName, photo, ProfileCompleteness.IsRequired(configuration));
    }
}
