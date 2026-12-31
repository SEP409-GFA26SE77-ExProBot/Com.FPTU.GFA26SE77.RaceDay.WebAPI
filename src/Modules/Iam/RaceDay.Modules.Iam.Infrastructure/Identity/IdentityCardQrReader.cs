using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RaceDay.Modules.Iam.Domain.Users;
using SkiaSharp;

namespace RaceDay.Modules.Iam.Infrastructure.Identity;

/// <summary>
/// Đọc mã QR trên CCCD gắn chip. Nội dung QR gồm các trường cách nhau bằng dấu «|»:
/// số CCCD | số CMND cũ | họ tên | ngày sinh ddMMyyyy | giới tính | địa chỉ | ngày cấp.
/// Chỉ lấy bốn trường cần cho hồ sơ; các trường còn lại bị bỏ ngay, không lưu và không ghi log.
/// </summary>
public static partial class IdentityCardQrReader
{
    private const int MaxFullNameLength = 100;

    [GeneratedRegex("^[0-9]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex CardNumber();

    /// <summary>Null khi ảnh không có QR đọc được hoặc QR không phải của CCCD.</summary>
    public static IdentityCardFields? Read(SKBitmap bitmap)
    {
        var reader = new ZXingCpp.BarcodeReader
        {
            Formats = ZXingCpp.BarcodeFormat.QRCode,
            TryHarder = true,
            TryRotate = true,
            TryDownscale = true
        };
        using var gray = Gray(bitmap);
        foreach (var code in reader.Read(gray.GetPixelSpan(), gray.Width, gray.Height, ZXingCpp.ImageFormat.Lum, gray.RowBytes, 1))
        {
            if (Parse(Decode(code.Bytes)) is { } card) return card;
        }

        return null;
    }

    public static IdentityCardFields? Parse(string? text)
    {
        var parts = text?.Split('|');
        if (parts is not { Length: >= 5 } || !CardNumber().IsMatch(parts[0].Trim())) return null;

        var name = parts[2].Trim().Normalize(NormalizationForm.FormC);
        return new IdentityCardFields(
            parts[0].Trim(),
            name.Length is > 0 and <= MaxFullNameLength ? name : null,
            DateOnly.TryParseExact(parts[3].Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth)
                ? birth : null,
            parts[4].Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant() switch
            {
                "nam" => Gender.Male,
                "nữ" => Gender.Female,
                _ => null
            });
    }

    /// <summary>QR của CCCD không khai báo bảng mã nên thư viện có thể đoán sai; đọc bytes gốc theo UTF-8.</summary>
    private static string? Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static SKBitmap Gray(SKBitmap bitmap)
    {
        var gray = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Gray8, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(gray);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(bitmap, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), null);
        return gray;
    }
}
