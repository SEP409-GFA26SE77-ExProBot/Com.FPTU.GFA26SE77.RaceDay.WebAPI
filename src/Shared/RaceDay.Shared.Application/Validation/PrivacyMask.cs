namespace RaceDay.Shared.Application.Validation;

/// <summary>
/// Che thông tin riêng tư khi hiện cho người khác: giữ 2 ký tự đầu và 2 ký tự đứng ngay trước 2 ký tự cuối,
/// phần còn lại là «x». VD 0901239456 → 09xxxx94xx.
/// </summary>
public static class PrivacyMask
{
    private const char Hidden = 'x';

    /// <summary>Chuỗi ngắn chỉ giữ 2 ký tự đầu, vì giữ thêm nhóm giữa là gần như lộ hết.</summary>
    private const int MinLengthForMiddle = 8;

    public static string Text(string value)
    {
        var text = value.Trim();
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var middle = source.Length >= MinLengthForMiddle && i >= source.Length - 4 && i < source.Length - 2;
                span[i] = i < 2 || middle ? source[i] : Hidden;
            }
        });
    }

    /// <summary>Số điện thoại, đưa +84 về 0 trước khi che.</summary>
    public static string Phone(string value)
    {
        var phone = InputRules.NormalizePhone(value);
        return Text(phone.StartsWith("+84", StringComparison.Ordinal) ? "0" + phone[3..] : phone);
    }

    /// <summary>Chỉ hiện năm sinh: xx/xx/1998.</summary>
    public static string DateOfBirth(DateOnly value)
        => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"xx/xx/{value.Year:0000}");
}
