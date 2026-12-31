using System.Text.RegularExpressions;

namespace RaceDay.Shared.Application.Validation;

/// <summary>Shared format / range checks for API inputs (phone, dates, geo, …).</summary>
public static partial class InputRules
{
    public const int MinRunnerAgeYears = 5;
    public const int MaxPersonAgeYears = 100;
    public const int MaxEventYearsAhead = 5;
    public const int MaxEventDaysPast = 30;

    public const int MinHeightCm = 100;
    public const int MaxHeightCm = 250;
    public const int MinWeightKg = 25;
    public const int MaxWeightKg = 250;

    /// <summary>VN mobile: 03/05/07/08/09 + 8 digits, or +84 then same.</summary>
    [GeneratedRegex(@"^(0|\+84)(3|5|7|8|9)\d{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex VietnamMobileRegex();

    /// <summary>CCCD / thẻ Căn cước: 12 chữ số. Không nhận CMND 9 số (hết giá trị từ 01/01/2025).</summary>
    [GeneratedRegex(@"^[0-9]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex CitizenIdNumberRegex();

    /// <summary>Hộ chiếu: 6–12 ký tự chữ hoặc số (VD VN: B1234567; một số nước chỉ có số).</summary>
    [GeneratedRegex(@"^[A-Z0-9]{6,12}$", RegexOptions.CultureInvariant)]
    private static partial Regex PassportNumberRegex();

    /// <summary>ABO with optional Rh: O, A, B, AB, O+, A-, …</summary>
    [GeneratedRegex(@"^(A|B|AB|O)([+-])?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BloodTypeRegex();

    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var chars = phone.Trim().Where(c => c is not (' ' or '-' or '.' or '(' or ')')).ToArray();
        return new string(chars);
    }

    public static bool IsValidVietnamPhone(string? phone)
    {
        var normalized = NormalizePhone(phone);
        return normalized.Length > 0 && VietnamMobileRegex().IsMatch(normalized);
    }

    public static bool IsValidOptionalVietnamPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return true;
        }

        var normalized = NormalizePhone(phone);
        // Placeholder draft (vd. gói cũ lưu 0000000000) — coi như chưa điền.
        if (normalized.Length == 0 || normalized.All(static c => c == '0'))
        {
            return true;
        }

        return IsValidVietnamPhone(phone);
    }

    /// <summary>Chuẩn hóa SĐT; trả empty nếu placeholder toàn số 0.</summary>
    public static string NormalizeOptionalPhoneOrEmpty(string? phone)
    {
        var normalized = NormalizePhone(phone);
        if (normalized.Length == 0 || normalized.All(static c => c == '0'))
        {
            return string.Empty;
        }

        return normalized;
    }

    public static bool IsValidDateOfBirth(DateOnly? dateOfBirth, DateOnly today)
    {
        if (dateOfBirth is null)
        {
            return true;
        }

        var dob = dateOfBirth.Value;
        if (dob > today)
        {
            return false;
        }

        var oldest = today.AddYears(-MaxPersonAgeYears);
        var youngest = today.AddYears(-MinRunnerAgeYears);
        return dob >= oldest && dob <= youngest;
    }

    public static bool IsValidEventDate(DateOnly eventDate, DateOnly today)
    {
        var min = today.AddDays(-MaxEventDaysPast);
        var max = today.AddYears(MaxEventYearsAhead);
        return eventDate >= min && eventDate <= max;
    }

    public static bool IsValidLatitude(double lat) => lat is >= -90 and <= 90;

    public static bool IsValidLongitude(double lng) => lng is >= -180 and <= 180;

    public static string? NormalizeIdNumber(string? idNumber)
    {
        if (string.IsNullOrWhiteSpace(idNumber))
        {
            return null;
        }

        return idNumber.Trim().ToUpperInvariant();
    }

    /// <summary>Số CCCD hoặc thẻ Căn cước: đúng 12 chữ số.</summary>
    public static bool IsCitizenIdNumber(string? idNumber)
        => NormalizeIdNumber(idNumber) is { } normalized && CitizenIdNumberRegex().IsMatch(normalized);

    /// <summary>Số hộ chiếu: 6–12 chữ và số. Chuỗi đúng 12 chữ số là số CCCD, không phải hộ chiếu.</summary>
    public static bool IsPassportNumber(string? idNumber)
        => NormalizeIdNumber(idNumber) is { } normalized && PassportNumberRegex().IsMatch(normalized)
           && !CitizenIdNumberRegex().IsMatch(normalized);

    /// <summary>
    /// Chưa biết loại giấy tờ: CCCD 12 số, hoặc hộ chiếu có ít nhất một chữ cái.
    /// Chuỗi 9 số bị từ chối vì không phân biệt được với CMND.
    /// </summary>
    public static bool IsValidOptionalIdNumber(string? idNumber)
    {
        var normalized = NormalizeIdNumber(idNumber);
        return normalized is null || IsCitizenIdNumber(normalized)
               || (IsPassportNumber(normalized) && normalized.Any(char.IsAsciiLetter));
    }

    /// <summary>
    /// Đúng dạng của CCCD hoặc hộ chiếu. Dùng khi loại giấy tờ được kiểm ở bước sau theo ảnh trong hồ sơ
    /// (hộ chiếu chỉ có số vẫn đi qua được).
    /// </summary>
    public static bool IsValidOptionalIdNumberFormat(string? idNumber)
    {
        var normalized = NormalizeIdNumber(idNumber);
        return normalized is null || IsCitizenIdNumber(normalized) || IsPassportNumber(normalized);
    }

    public static bool IsValidOptionalBloodType(string? bloodType)
        => string.IsNullOrWhiteSpace(bloodType) || BloodTypeRegex().IsMatch(bloodType.Trim());

    public static bool IsValidOptionalGender(string? gender)
    {
        if (string.IsNullOrWhiteSpace(gender))
        {
            return true;
        }

        return gender.Trim().ToLowerInvariant() is "male" or "female" or "other"
            or "nam" or "nữ" or "nu";
    }

    public static bool IsValidOptionalHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var value = url.Trim();
        if (value.StartsWith('/'))
        {
            return value.Length > 1 && value.Length <= 500;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
               && value.Length <= 500;
    }
}
