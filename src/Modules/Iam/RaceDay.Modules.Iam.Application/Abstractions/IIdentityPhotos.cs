using RaceDay.Modules.Iam.Domain.Users;

namespace RaceDay.Modules.Iam.Application.Abstractions;

public interface IIdentityPhotoRepository
{
    Task<IdentityPhoto?> GetAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlySet<Guid>> ListUserIdsWithPhotoAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
    void Add(IdentityPhoto photo);
    void Remove(IdentityPhoto photo);
}

/// <summary>Kho ảnh giấy tờ. File được mã hóa trước khi rời khỏi API và chỉ đọc lại được bằng khóa của hệ thống.</summary>
public interface IIdentityPhotoStore
{
    /// <summary>Lưu thành file mới và trả tên file. Mỗi lần gọi là một tên khác.</summary>
    Task<string> SaveAsync(byte[] jpeg, CancellationToken cancellationToken = default);
    Task<byte[]?> ReadAsync(string storageKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}

/// <param name="Jpeg">Ảnh đã vẽ lại: đúng chiều, không còn vị trí GPS và thông tin máy chụp.</param>
/// <param name="Card">Null khi không yêu cầu đọc QR hoặc ảnh không có QR của CCCD.</param>
public sealed record IdentityImage(byte[] Jpeg, IdentityCardFields? Card);

public interface IIdentityImageReader
{
    /// <summary>Null khi file không phải ảnh mở được hoặc vượt quá số điểm ảnh cho phép.</summary>
    IdentityImage? Read(byte[] file, bool readCardQr);
}
