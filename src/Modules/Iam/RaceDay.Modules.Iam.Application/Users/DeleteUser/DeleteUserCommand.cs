using MediatR;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Application.Users.DeleteUser;

public sealed record DeleteUserCommand(Guid UserId) : IRequest;

public sealed class DeleteUserCommandHandler(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    IIdentityPhotoRepository? photos = null,
    IIdentityPhotoStore? photoStore = null) : IRequestHandler<DeleteUserCommand>
{
    public async Task Handle(DeleteUserCommand request, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy người dùng.");

        // Dòng trong iam.identity_photos bị xóa theo tài khoản, còn file ở kho riêng tư phải xóa tại đây.
        // Không xóa được file thì dừng, để Admin thử lại thay vì bỏ sót ảnh giấy tờ.
        if (photos is not null && photoStore is not null
            && await photos.GetAsync(user.Id, cancellationToken) is { } photo)
        {
            await photoStore.DeleteAsync(photo.StorageKey, cancellationToken);
            photos.Remove(photo);
        }

        var email = user.Email;
        users.Remove(user);

        await eventBus.PublishAsync(new UserDeletedIntegrationEvent(request.UserId, email), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
