using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Domain.Users;

/// <summary>Bốn trường lấy từ mã QR trên CCCD. Số CMND cũ, địa chỉ và ngày cấp trong QR không được giữ lại.</summary>
public sealed record IdentityCardFields(string? IdNumber, string? FullName, DateOnly? DateOfBirth, Gender? Gender);

/// <summary>Ảnh giấy tờ tùy thân trong hồ sơ, mỗi tài khoản một ảnh. File nằm ở kho riêng tư và đã mã hóa.</summary>
public sealed class IdentityPhoto
{
    /// <summary>Phiên bản Điều khoản sử dụng mà VĐV đồng ý khi tải ảnh.</summary>
    public const string CurrentConsentVersion = "1.8";

    /// <summary>Từ đủ tuổi này phải có thẻ căn cước nên không dùng giấy tờ của người giám hộ được nữa.</summary>
    public const int GuardianDocumentMaxAge = 14;

    public Guid UserId { get; private set; }
    public string DocumentType { get; private set; } = string.Empty;
    public bool IsGuardianDocument { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string? QrIdNumber { get; private set; }
    public string? QrFullName { get; private set; }
    public DateOnly? QrDateOfBirth { get; private set; }
    public Gender? QrGender { get; private set; }
    public DateTime ConsentAtUtc { get; private set; }
    public string ConsentVersion { get; private set; } = string.Empty;
    public DateTime UploadedAtUtc { get; private set; }

    private IdentityPhoto()
    {
    }

    public static IdentityPhoto Create(Guid userId, string documentType, bool isGuardianDocument, string storageKey,
        IdentityCardFields? card, DateTime nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Tài khoản không hợp lệ.");
        }

        var photo = new IdentityPhoto { UserId = userId };
        photo.Replace(documentType, isGuardianDocument, storageKey, card, nowUtc);
        return photo;
    }

    /// <summary>Thay ảnh: mọi thông tin của ảnh cũ bị ghi đè, kể cả dữ liệu đọc từ QR.</summary>
    public void Replace(string documentType, bool isGuardianDocument, string storageKey, IdentityCardFields? card, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(documentType) || string.IsNullOrWhiteSpace(storageKey))
        {
            throw new DomainException("Ảnh giấy tờ không hợp lệ.");
        }

        DocumentType = documentType;
        IsGuardianDocument = isGuardianDocument;
        StorageKey = storageKey;
        QrIdNumber = card?.IdNumber;
        QrFullName = card?.FullName;
        QrDateOfBirth = card?.DateOfBirth;
        QrGender = card?.Gender;
        ConsentAtUtc = nowUtc;
        ConsentVersion = CurrentConsentVersion;
        UploadedAtUtc = nowUtc;
    }

    public bool HasQr => QrIdNumber is not null;

    /// <summary>Giấy tờ của người giám hộ chỉ dùng được khi VĐV dưới 14 tuổi.</summary>
    public bool IsUsableFor(DateOnly? dateOfBirth, DateOnly today)
        => !IsGuardianDocument || dateOfBirth is not { } birth || birth.AddYears(GuardianDocumentMaxAge) > today;
}
