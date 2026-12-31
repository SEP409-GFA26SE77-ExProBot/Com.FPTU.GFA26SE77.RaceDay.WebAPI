using System.Text.Json;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Application.Users;

// ─────────────────────────────────────────────────────────────────────────────
// Ảnh giấy tờ tùy thân trong hồ sơ: VĐV tải mặt trước CCCD / thẻ Căn cước hoặc trang có ảnh của hộ chiếu.
// CCCD có QR thì trả các trường đọc được để web và app tự điền; không đọc được thì ảnh vẫn được lưu.
// Ảnh là dữ liệu cá nhân nhạy cảm: mã hóa trước khi lưu, không có URL, không ghi nội dung QR vào log.
// ─────────────────────────────────────────────────────────────────────────────

public sealed record IdentityPhotoFieldsDto(string? IdNumber, string? FullName, DateOnly? DateOfBirth, GenderDto? Gender);

/// <param name="QrDetected">Null khi ảnh không thuộc loại được đọc QR (hộ chiếu, giấy tờ của người giám hộ).</param>
public sealed record IdentityPhotoUploadDto(
    string DocumentType,
    bool IsGuardianDocument,
    DateTime UploadedAt,
    bool? QrDetected,
    IdentityPhotoFieldsDto? Fields);

public static class IdentityPhotoPolicy
{
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Kiểm nội dung file, không tin tên file và Content-Type do máy khách gửi.</summary>
    public static bool IsJpegOrPng(ReadOnlySpan<byte> file)
        => file.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })
           || file.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
}

public sealed record UploadIdentityPhotoCommand(byte[] File, string? DocumentType, bool IsGuardianDocument, bool Consent)
    : IRequest<IdentityPhotoUploadDto>;

public sealed class UploadIdentityPhotoCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    IIdentityPhotoRepository photos,
    IIdentityPhotoStore store,
    IIdentityImageReader images,
    IUnitOfWork unitOfWork,
    ILogger<UploadIdentityPhotoCommandHandler> logger) : IRequestHandler<UploadIdentityPhotoCommand, IdentityPhotoUploadDto>
{
    public async Task<IdentityPhotoUploadDto> Handle(UploadIdentityPhotoCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Bạn cần đăng nhập.");
        if (!request.Consent)
        {
            throw new DomainException("Bạn cần đồng ý để RaceDay lưu ảnh giấy tờ trước khi tải ảnh.");
        }

        var documentType = request.DocumentType?.Trim().ToLowerInvariant();
        if (!IdentityDocuments.IsKnown(documentType))
        {
            throw new DomainException("Hãy chọn CCCD, thẻ Căn cước hoặc hộ chiếu. RaceDay không nhận CMND.");
        }

        if (request.File.Length == 0 || request.File.Length > IdentityPhotoPolicy.MaxBytes)
        {
            throw new DomainException("Ảnh giấy tờ tối đa 5 MB.");
        }

        if (!IdentityPhotoPolicy.IsJpegOrPng(request.File))
        {
            throw new DomainException("Chỉ nhận ảnh JPG hoặc PNG.");
        }

        _ = await users.GetByIdAsync(userId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy người dùng.");

        // QR trên giấy tờ của người giám hộ sẽ đổi họ tên và ngày sinh của VĐV thành của người giám hộ nên không đọc.
        var readCard = documentType == IdentityDocuments.CitizenId && !request.IsGuardianDocument;
        var image = images.Read(request.File, readCard)
            ?? throw new DomainException("Không mở được ảnh. Hãy chụp lại hoặc chọn ảnh khác.");

        var now = DateTime.UtcNow;
        var photo = await photos.GetAsync(userId, cancellationToken);
        var oldKey = photo?.StorageKey;
        var newKey = await store.SaveAsync(image.Jpeg, cancellationToken);
        try
        {
            if (photo is null)
            {
                photo = IdentityPhoto.Create(userId, documentType!, request.IsGuardianDocument, newKey, image.Card, now);
                photos.Add(photo);
            }
            else
            {
                photo.Replace(documentType!, request.IsGuardianDocument, newKey, image.Card, now);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await TryDeleteAsync(newKey);
            throw;
        }

        if (oldKey is not null)
        {
            await TryDeleteAsync(oldKey);
        }

        return new IdentityPhotoUploadDto(photo.DocumentType, photo.IsGuardianDocument, photo.UploadedAtUtc,
            readCard ? image.Card is not null : null,
            image.Card is { } card
                ? new IdentityPhotoFieldsDto(card.IdNumber, card.FullName, card.DateOfBirth, card.Gender?.ToDto())
                : null);
    }

    /// <summary>File thừa đã mã hóa, không có hàng nào trỏ tới: ghi log để dọn sau, không làm hỏng lượt tải của VĐV.</summary>
    private async Task TryDeleteAsync(string key)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await store.DeleteAsync(key, timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not delete identity photo file {StorageKey}", key);
        }
    }
}

public sealed record GetMyIdentityPhotoQuery : IRequest<byte[]?>;

public sealed class GetMyIdentityPhotoQueryHandler(ICurrentUserAccessor currentUser, IIdentityPhotoQuery photos)
    : IRequestHandler<GetMyIdentityPhotoQuery, byte[]?>
{
    public Task<byte[]?> Handle(GetMyIdentityPhotoQuery request, CancellationToken cancellationToken)
        => photos.ReadAsync(currentUser.UserId ?? throw new DomainException("Bạn cần đăng nhập."), cancellationToken);
}

/// <summary>Admin xóa ảnh khi VĐV rút đồng ý hoặc yêu cầu xóa. Xóa cả dữ liệu đọc từ QR.</summary>
public sealed record DeleteIdentityPhotoCommand(Guid UserId) : IRequest;

public sealed class DeleteIdentityPhotoCommandHandler(
    ICurrentUserAccessor currentUser,
    IIdentityPhotoRepository photos,
    IIdentityPhotoStore store,
    IUnitOfWork unitOfWork,
    IEventBus eventBus) : IRequestHandler<DeleteIdentityPhotoCommand>
{
    public async Task Handle(DeleteIdentityPhotoCommand request, CancellationToken cancellationToken)
    {
        var photo = await photos.GetAsync(request.UserId, cancellationToken)
            ?? throw new DomainException("Tài khoản này chưa có ảnh giấy tờ.");

        // Xóa file trước: file còn thì hàng phải còn để Admin bấm lại được.
        await store.DeleteAsync(photo.StorageKey, cancellationToken);
        photos.Remove(photo);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(new AuditRecordIntegrationEvent("IdentityPhotoDeleted", currentUser.UserId, "User",
            request.UserId.ToString(), JsonSerializer.Serialize(new { documentType = photo.DocumentType })), cancellationToken);
    }
}

public sealed class IdentityPhotoQuery(IIdentityPhotoRepository photos, IIdentityPhotoStore store) : IIdentityPhotoQuery
{
    public async Task<IdentityPhotoSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
        => await photos.GetAsync(userId, cancellationToken) is { } photo
            ? new IdentityPhotoSummary(photo.DocumentType, photo.IsGuardianDocument, photo.UploadedAtUtc,
                photo.HasQr
                    ? new IdentityQrFields(photo.QrIdNumber, photo.QrFullName, photo.QrDateOfBirth, photo.QrGender?.ToString())
                    : null)
            : null;

    public async Task<byte[]?> ReadAsync(Guid userId, CancellationToken cancellationToken = default)
        => await photos.GetAsync(userId, cancellationToken) is { } photo
            ? await store.ReadAsync(photo.StorageKey, cancellationToken)
            : null;
}
