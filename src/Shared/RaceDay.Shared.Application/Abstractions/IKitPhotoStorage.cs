namespace RaceDay.Shared.Application.Abstractions;

public interface IKitPhotoStorage
{
    Task SaveAsync(Guid key, byte[] photo, CancellationToken cancellationToken);
    Task<byte[]?> ReadAsync(Guid key, CancellationToken cancellationToken);
    Task DeleteAsync(Guid key, CancellationToken cancellationToken);
}
