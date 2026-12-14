using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

public sealed record ProfileCreateResult(bool Created, string? Path, string Message);

/// <summary>
/// Tạo file cấu hình chưa ghép trong thư mục hồ sơ. Không gọi CreateNewDraft của CLI.
/// </summary>
public static class OrganizerProfileFactory
{
    public static ProfileCreateResult TryCreateFromEntry(
        string directory,
        string? enteredName,
        bool cancelled,
        Action<string>? afterValidation = null)
    {
        if (cancelled || enteredName is null)
        {
            return new ProfileCreateResult(false, null, "Đã hủy. File đang chọn được giữ nguyên.");
        }

        return TryCreate(directory, enteredName, afterValidation);
    }

    public static ProfileCreateResult TryCreate(string directory, string? rawName, Action<string>? afterValidation = null)
    {
        if (!OrganizerProfileNames.TryBuildFileName(rawName, out var fileName, out var nameError))
        {
            return new ProfileCreateResult(false, null, nameError);
        }

        try
        {
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ProfileCreateResult(false, null, "Không tạo được thư mục cấu hình. File đang chọn được giữ nguyên.");
        }

        var existing = Directory.EnumerateFiles(directory)
            .Select(path => Path.GetFileName(path))
            .OfType<string>();
        if (!OrganizerProfileNames.TryAcceptName(fileName, existing, out var duplicateError))
        {
            return new ProfileCreateResult(false, null, duplicateError);
        }

        var path = Path.Combine(directory, fileName);
        afterValidation?.Invoke(path);

        var draft = GatewayPairingWorkflow.CreateUnpairedDraft();
        GatewayConfigLoader.SetString(draft, "Api", "BaseUrl", OrganizerBackend.BaseUrl);
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", "");
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", "");
        try
        {
            GatewayConfigStore.CreateExclusive(path, draft);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ProfileCreateResult(
                false,
                null,
                "Không tạo được file. Tên này vừa được dùng hoặc không ghi được. File đang chọn được giữ nguyên.");
        }

        return new ProfileCreateResult(true, path, "Đã tạo cấu hình.");
    }
}
