using RaceDay.Shared.Application.Validation;

namespace RaceDay.Modules.Iam.Contracts.Profiles;

/// <summary>Loại giấy tờ được nhận. Không nhận CMND.</summary>
public static class IdentityDocuments
{
    /// <summary>CCCD gắn chip hoặc thẻ Căn cước.</summary>
    public const string CitizenId = "cccd";
    public const string Passport = "passport";

    public static bool IsKnown(string? documentType) => documentType is CitizenId or Passport;

    /// <summary>Số giấy tờ có đúng dạng của loại đã chọn không. Chưa chọn loại thì nhận dạng của cả hai.</summary>
    public static bool IsNumberValid(string? documentType, string? idNumber) => documentType switch
    {
        CitizenId => InputRules.IsCitizenIdNumber(idNumber),
        Passport => InputRules.IsPassportNumber(idNumber),
        _ => !string.IsNullOrWhiteSpace(idNumber) && InputRules.IsValidOptionalIdNumber(idNumber)
    };
}

/// <summary>Các trường đọc được từ mã QR trên CCCD. Null khi QR thiếu trường đó.</summary>
public sealed record IdentityQrFields(string? IdNumber, string? FullName, DateOnly? DateOfBirth, string? Gender);

/// <param name="Qr">Null khi ảnh không có QR đọc được, là hộ chiếu, hoặc là giấy tờ của người giám hộ.</param>
public sealed record IdentityPhotoSummary(
    string DocumentType,
    bool IsGuardianDocument,
    DateTime UploadedAtUtc,
    IdentityQrFields? Qr);

/// <summary>Ảnh giấy tờ trong hồ sơ. Nơi gọi phải tự kiểm quyền xem trước khi đọc ảnh.</summary>
public interface IIdentityPhotoQuery
{
    Task<IdentityPhotoSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Ảnh JPEG đã giải mã. Null khi chưa có ảnh.</summary>
    Task<byte[]?> ReadAsync(Guid userId, CancellationToken cancellationToken = default);
}
