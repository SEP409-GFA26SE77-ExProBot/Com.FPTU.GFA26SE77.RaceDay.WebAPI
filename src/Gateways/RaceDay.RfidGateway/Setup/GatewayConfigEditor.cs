using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;

namespace RaceDay.RfidGateway.Setup;

public enum GatewayConfigEditStatus
{
    Saved,
    Cancelled,
    Invalid,
    NeedsConfirmation,
    Conflict,
    WriteFailed
}

public sealed record GatewayConfigFieldCheck(bool Ok, string Message, string BaseUrl, string Host, int Port);

public sealed record GatewayConfigEditResult(GatewayConfigEditStatus Status, string Message, string? GatewayBaseUrl)
{
    public bool Saved => Status == GatewayConfigEditStatus.Saved;
}

/// <summary>
/// Ảnh chụp file cấu hình lúc mở hộp thoại. Không giữ ServiceKey ở dạng chuỗi riêng.
/// </summary>
public sealed class GatewayConfigEditSession
{
    internal GatewayConfigEditSession(
        string path,
        byte[] originalBytes,
        string baseUrl,
        string host,
        string portText,
        string readerId,
        bool serviceKeyConfigured)
    {
        Path = path;
        OriginalBytes = originalBytes;
        BaseUrl = baseUrl;
        Host = host;
        PortText = portText;
        ReaderId = readerId;
        ServiceKeyConfigured = serviceKeyConfigured;
    }

    public string Path { get; }

    public string BaseUrl { get; }

    public string Host { get; }

    public string PortText { get; }

    public string ReaderId { get; }

    public bool ServiceKeyConfigured { get; }

    internal byte[] OriginalBytes { get; }
}

/// <summary>
/// Sửa Api.BaseUrl, Reader.Host và Reader.Port trên đúng file đang mở.
/// Không gọi mạng và không gửi ServiceKey.
/// </summary>
public static class GatewayConfigEditor
{
    public static GatewayConfigEditSession Open(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException("Chọn file cấu hình cục bộ.");
        }

        var fullPath = Path.GetFullPath(path);
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Không đọc được file cấu hình: {fullPath}");
        }

        var document = Parse(bytes, fullPath);
        var port = GatewayConfigLoader.ReadOptionalInt(document, "Reader", "Port");
        var serviceKey = GatewayConfigLoader.ReadString(document, "Api", "ServiceKey");
        return new GatewayConfigEditSession(
            fullPath,
            bytes,
            GatewayConfigLoader.ReadString(document, "Api", "BaseUrl") ?? "",
            GatewayConfigLoader.ReadString(document, "Reader", "Host") ?? "",
            port?.ToString(CultureInfo.InvariantCulture) ?? "",
            GatewayConfigLoader.ReadString(document, "Reader", "ReaderId") ?? "",
            !string.IsNullOrWhiteSpace(serviceKey));
    }

    public static GatewayConfigEditResult TryApplyFromEntry(
        GatewayConfigEditSession session,
        string? baseUrl,
        string? host,
        string? portText,
        bool cancelled,
        bool urlChangeAccepted,
        Func<string, JsonObject, Exception?>? trySave = null)
    {
        if (cancelled)
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.Cancelled,
                "Đã hủy. File cấu hình được giữ nguyên.",
                null);
        }

        return TryApply(session, baseUrl, host, portText, urlChangeAccepted, trySave);
    }

    /// <summary>
    /// Lưu IP/cổng cho ứng dụng Organizer. URL trong file trở thành backend chính thức.
    /// Khóa của môi trường khác bị xóa trong cùng lần ghi, nên không gắn với domain mới.
    /// </summary>
    public static GatewayConfigEditResult TryApplyOrganizerHardware(
        GatewayConfigEditSession session,
        string? host,
        string? portText,
        bool cancelled,
        Func<string, JsonObject, Exception?>? trySave = null)
    {
        if (cancelled)
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.Cancelled,
                "Đã hủy. File cấu hình được giữ nguyên.",
                null);
        }

        return TryApply(
            session,
            OrganizerBackend.BaseUrl,
            host,
            portText,
            urlChangeAccepted: true,
            trySave,
            adoptOfficialBackend: true);
    }

    public static GatewayConfigEditResult TryApply(
        GatewayConfigEditSession session,
        string? baseUrl,
        string? host,
        string? portText,
        bool urlChangeAccepted,
        Func<string, JsonObject, Exception?>? trySave = null,
        bool adoptOfficialBackend = false)
    {
        var check = Check(baseUrl, host, portText);
        if (!check.Ok)
        {
            return new GatewayConfigEditResult(GatewayConfigEditStatus.Invalid, check.Message, null);
        }

        if (UrlChanged(session.BaseUrl, check.BaseUrl) && !urlChangeAccepted)
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.NeedsConfirmation,
                UrlChangeWarning(session.BaseUrl, check.BaseUrl),
                null);
        }

        if (!File.Exists(session.Path))
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.Conflict,
                "File cấu hình không còn sau khi mở hộp thoại. Hãy tải lại trước khi lưu. File không được tạo lại.",
                null);
        }

        byte[] current;
        try
        {
            current = File.ReadAllBytes(session.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.WriteFailed,
                "Không đọc lại được file cấu hình trước khi lưu. File hiện tại được giữ nguyên.",
                null);
        }

        if (!current.AsSpan().SequenceEqual(session.OriginalBytes))
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.Conflict,
                "File cấu hình đã thay đổi từ khi mở hộp thoại. Hãy tải lại trước khi lưu. File hiện tại được giữ nguyên.",
                null);
        }

        if (!UrlChanged(session.BaseUrl, check.BaseUrl)
            && string.Equals(session.Host.Trim(), check.Host, StringComparison.Ordinal)
            && string.Equals(session.PortText, check.Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.Saved,
                "Không có thay đổi. File cấu hình được giữ nguyên.",
                session.BaseUrl);
        }

        var document = Parse(session.OriginalBytes, session.Path);
        var dropForeignKey = adoptOfficialBackend && !OrganizerBackend.SameEnvironment(session.BaseUrl);
        GatewayConfigLoader.SetString(document, "Api", "BaseUrl", check.BaseUrl);
        GatewayConfigLoader.SetString(document, "Reader", "Host", check.Host);
        GatewayConfigLoader.SetInt(document, "Reader", "Port", check.Port);
        if (dropForeignKey)
        {
            GatewayConfigLoader.SetString(document, "Api", "ServiceKey", "");
        }

        var save = trySave ?? GatewayConfigStore.TrySave;
        Exception? failure;
        try
        {
            failure = save(session.Path, document);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        if (failure is not null)
        {
            return new GatewayConfigEditResult(
                GatewayConfigEditStatus.WriteFailed,
                "Không ghi được cấu hình. File cũ được giữ nguyên."
                + Environment.NewLine
                + GatewayConfigStore.DescribeNotWritable(session.Path),
                null);
        }

        var savedMessage = dropForeignKey
            ? $"Đã lưu {session.Path}. Ứng dụng dùng {check.BaseUrl}. Khóa của môi trường cũ không được gửi. Hãy ghép lại đầu đọc."
            : adoptOfficialBackend
                ? $"Đã lưu {session.Path}. Ứng dụng dùng {check.BaseUrl}."
                : $"Đã lưu {session.Path}. Lần chạy Gateway tiếp theo sẽ dùng URL: {check.BaseUrl}. Ô URL đăng nhập giữ nguyên.";
        return new GatewayConfigEditResult(GatewayConfigEditStatus.Saved, savedMessage, check.BaseUrl);
    }

    public static GatewayConfigFieldCheck Check(string? baseUrl, string? host, string? portText)
    {
        var errors = new List<string>();
        var url = (baseUrl ?? "").Trim();
        var readerHost = (host ?? "").Trim();
        var port = 0;
        if (!GatewayConfigRules.IsValidBaseUrl(url))
        {
            errors.Add("Api:BaseUrl không hợp lệ.");
        }

        if (!GatewayConfigRules.IsValidHost(readerHost))
        {
            errors.Add("Reader:Host không hợp lệ.");
        }

        if (!GatewayConfigRules.TryParsePort(portText, out port))
        {
            errors.Add(DescribePortError(portText));
        }

        return new GatewayConfigFieldCheck(
            errors.Count == 0,
            string.Join(Environment.NewLine, errors),
            url,
            readerHost,
            port);
    }

    public static bool UrlChanged(string? current, string? proposed) =>
        !string.Equals((current ?? "").Trim(), (proposed ?? "").Trim(), StringComparison.Ordinal);

    public static string UrlChangeWarning(string? current, string? proposed) =>
        string.Join(Environment.NewLine,
        [
            "URL WebAPI của Gateway sẽ đổi.",
            "",
            "URL hiện tại:",
            (current ?? "").Trim(),
            "",
            "URL mới:",
            (proposed ?? "").Trim(),
            "",
            "URL mới phải vẫn trỏ đến cùng WebAPI và cùng database đã dùng để ghép đầu đọc này.",
            "Ứng dụng không gửi ServiceKey tới URL mới để kiểm tra kết nối.",
            "",
            "Nếu đây là môi trường khác, đừng lưu URL này. Hãy tạo cấu hình mới và ghép đầu đọc ở môi trường đó.",
            "",
            "Tiếp tục lưu URL mới?"
        ]);

    public static string DescribeServiceKey(bool configured) =>
        configured ? "ServiceKey: đã cấu hình" : "ServiceKey: chưa cấu hình";

    public static string DescribeNextRunUrl(string? baseUrl) =>
        string.IsNullOrWhiteSpace(baseUrl)
            ? "URL Gateway (lần chạy sau): (chưa có)"
            : "URL Gateway (lần chạy sau): " + baseUrl.Trim();

    public static string DescribeMissingFileUrl() => "URL Gateway (lần chạy sau): (chưa có file)";

    public static string DescribeUnreadableUrl() => "URL Gateway (lần chạy sau): (không đọc được file)";

    /// <summary>
    /// Lưu IP/cổng giữ URL đã có trong file. Chỉ file chưa có URL mới nhận URL đăng nhập.
    /// </summary>
    public static string ResolveEndpointSaveBaseUrl(string? existingBaseUrl, string? loginBaseUrl) =>
        string.IsNullOrWhiteSpace(existingBaseUrl) ? (loginBaseUrl ?? "").Trim() : existingBaseUrl.Trim();

    private static string DescribePortError(string? portText)
    {
        if (!string.IsNullOrWhiteSpace(portText)
            && int.TryParse(portText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            && !GatewayConfigRules.IsValidPort(parsed))
        {
            return "Reader:Port phải từ 1 đến 65535.";
        }

        return "Reader:Port phải là số nguyên.";
    }

    private static JsonObject Parse(byte[] bytes, string path)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"File cấu hình không phải JSON hợp lệ: {path}");
        }

        if (node is not JsonObject document)
        {
            throw new InvalidOperationException($"File cấu hình phải là JSON object: {path}");
        }

        return document;
    }
}
