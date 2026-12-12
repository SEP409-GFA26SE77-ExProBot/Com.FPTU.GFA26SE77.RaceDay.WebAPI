namespace RaceDay.Modules.Event.Domain.Registrations;

/// <summary>Chuẩn hoá số CCCD / giấy tờ VĐV để so trùng: bỏ khoảng trắng, dấu chấm, gạch nối; viết hoa.</summary>
public static class RunnerIdNumber
{
    public const int MinLength = 6;
    public const int MaxLength = 30;

    /// <summary>Null khi trống. Không kiểm tra độ dài (validator lo phần đó).</summary>
    public static string? Normalize(string? idNumber)
    {
        if (string.IsNullOrWhiteSpace(idNumber))
        {
            return null;
        }

        var compact = new string(idNumber.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-')).ToArray());
        return compact.Length == 0 ? null : compact.ToUpperInvariant();
    }
}
