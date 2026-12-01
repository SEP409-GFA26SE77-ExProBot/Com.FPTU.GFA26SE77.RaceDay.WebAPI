namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Kiểm tra tên file cấu hình trước khi ghi. Không sửa tên người dùng đã nhập.
/// </summary>
public static class OrganizerProfileNames
{
    public const string PreferencesFileName = "organizer-ui.json";

    private static readonly HashSet<string> ReservedDevices = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static bool TryBuildFileName(string? rawName, out string fileName, out string error)
    {
        fileName = "";
        if (string.IsNullOrWhiteSpace(rawName))
        {
            error = "Tên cấu hình không được để trống.";
            return false;
        }

        if (rawName.EndsWith(' ') || rawName.EndsWith('.'))
        {
            error = "Tên không được kết thúc bằng dấu chấm hoặc khoảng trắng.";
            return false;
        }

        if (rawName.Contains('/') || rawName.Contains('\\') || rawName.Contains(':'))
        {
            error = "Tên chứa dấu phân cách đường dẫn.";
            return false;
        }

        if (rawName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "Tên chứa ký tự không được dùng trong tên file Windows.";
            return false;
        }

        const string suffix = ".json";
        fileName = rawName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? rawName : rawName + suffix;
        if (fileName is "." or ".." || fileName.Length > 255)
        {
            error = "Tên cấu hình không hợp lệ.";
            return false;
        }

        if (fileName.EndsWith(' ') || fileName.EndsWith('.'))
        {
            error = "Tên không được kết thúc bằng dấu chấm hoặc khoảng trắng.";
            return false;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(stem))
        {
            error = "Tên cấu hình không được để trống.";
            return false;
        }

        if (IsDeviceName(fileName))
        {
            error = "Tên này trùng tên thiết bị của Windows (CON, NUL, COM1, …).";
            return false;
        }

        if (fileName.Equals(PreferencesFileName, StringComparison.OrdinalIgnoreCase)
            || stem.Equals("organizer-ui", StringComparison.OrdinalIgnoreCase))
        {
            error = "Tên organizer-ui được dành cho tùy chọn giao diện.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool TryAcceptName(string fileName, IEnumerable<string> existingFileNames, out string error)
    {
        foreach (var standard in OrganizerUiPreferences.StandardFiles)
        {
            if (fileName.Equals(standard, StringComparison.OrdinalIgnoreCase))
            {
                error = $"Tên {fileName} được dành sẵn (start.json, finish.json, checkpoint1.json).";
                return false;
            }
        }

        foreach (var existing in existingFileNames)
        {
            if (!string.IsNullOrEmpty(existing)
                && existing.Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                error = $"Đã có file {existing}. Không ghi đè cấu hình cùng tên.";
                return false;
            }
        }

        error = "";
        return true;
    }

    private static bool IsDeviceName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        return IsReservedDeviceToken(fileName)
            || IsReservedDeviceToken(stem)
            || IsReservedDeviceToken(Head(fileName))
            || IsReservedDeviceToken(Head(stem));
    }

    private static string Head(string value)
    {
        var dot = value.IndexOf('.');
        return dot < 0 ? value : value[..dot];
    }

    private static bool IsReservedDeviceToken(string value)
    {
        var token = value.TrimEnd(' ', '.');
        return token.Length > 0 && ReservedDevices.Contains(token);
    }
}
