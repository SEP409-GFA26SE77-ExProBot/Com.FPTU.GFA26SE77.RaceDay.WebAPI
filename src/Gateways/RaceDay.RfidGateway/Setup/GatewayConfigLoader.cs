using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RaceDay.RfidGateway.Setup;

public sealed record LoadedGatewayConfig(string Path, GatewayRuntimeOptions Options, JsonObject Document)
{
    public IReadOnlyList<string> DescribeStartup() =>
    [
        $"Cấu hình: {Path}",
        $"ReaderId: {Options.ReaderId}",
        $"Reader: {Options.Host}:{Options.Port}",
        $"API: {Options.BaseUrl}"
    ];
}

/// <summary>
/// Nạp cấu hình theo thứ tự: appsettings.json cạnh EXE, rồi file --config ghi đè từng khóa.
/// Không đọc biến môi trường, để hai instance không vô tình dùng chung ReaderId.
/// </summary>
public static class GatewayConfigLoader
{
    public const string DefaultTimingReadsPath = "/api/v1/race-monitoring/timing-reads";
    public const string DefaultReadRequestsPath = "/api/v1/race-monitoring/rfid/read-requests";
    public const int DefaultPollIntervalMs = 1200;
    public const int DefaultRepeatSuppressSeconds = 15;

    public static LoadedGatewayConfig Load(string configuredPath, string baseDirectory, string workingDirectory)
    {
        var path = Resolve(configuredPath, baseDirectory, workingDirectory, requireExists: true);
        var appsettingsPath = System.IO.Path.Combine(baseDirectory, "appsettings.json");
        JsonObject? baseline = File.Exists(appsettingsPath) ? ReadObject(appsettingsPath) : null;
        var overlay = ReadObject(path);
        var merged = Merge(baseline, overlay);
        var options = Bind(merged, path);
        return new LoadedGatewayConfig(path, options, merged);
    }

    public static string Resolve(string configuredPath, string baseDirectory, string workingDirectory, bool requireExists)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new InvalidOperationException("Thiếu đường dẫn --config.");
        }

        string fullPath;
        if (Path.IsPathRooted(configuredPath))
        {
            fullPath = Path.GetFullPath(configuredPath);
            if (requireExists && !File.Exists(fullPath))
            {
                throw new InvalidOperationException($"Không tìm thấy file cấu hình: {fullPath}");
            }

            return fullPath;
        }

        var besideExe = Path.GetFullPath(Path.Combine(baseDirectory, configuredPath));
        if (File.Exists(besideExe))
        {
            return besideExe;
        }

        var besideWorkingDirectory = Path.GetFullPath(Path.Combine(workingDirectory, configuredPath));
        if (File.Exists(besideWorkingDirectory))
        {
            return besideWorkingDirectory;
        }

        if (requireExists)
        {
            throw new InvalidOperationException(
                $"Không tìm thấy file cấu hình '{configuredPath}'. Đã tìm: {besideExe} và {besideWorkingDirectory}.");
        }

        return besideExe;
    }

    public static JsonObject ReadObject(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Không đọc được file cấu hình: {path}");
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(text);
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

    public static JsonObject CreateNewDraft(string targetPath, string baseDirectory)
    {
        var appsettingsPath = Path.Combine(baseDirectory, "appsettings.json");
        var draft = File.Exists(appsettingsPath)
            ? ReadObject(appsettingsPath)
            : new JsonObject();

        if (string.IsNullOrWhiteSpace(ReadString(draft, "Api", "BaseUrl")))
        {
            SetString(draft, "Api", "BaseUrl", "http://localhost:5080");
        }

        if (ReadInt(draft, "Reader", "Port") is null)
        {
            SetInt(draft, "Reader", "Port", GatewayConfigRules.DefaultPort);
        }

        if (string.IsNullOrWhiteSpace(ReadString(draft, "Reader", "ReaderId")))
        {
            SetString(draft, "Reader", "ReaderId", "ypd-202");
        }

        var instance = InstanceName(targetPath);
        if (instance is "start" or "finish" or "checkpoint1")
        {
            var readerId = instance switch
            {
                "start" => "ypd-202-start",
                "finish" => "ypd-202-finish",
                _ => "ypd-202-checkpoint1"
            };
            SetString(draft, "Reader", "ReaderId", readerId);
            SetString(draft, "Reader", "Host", "");
        }

        return draft;
    }

    public static IReadOnlyList<string> Validate(JsonObject document)
    {
        var errors = new List<string>();
        RequireText(document, "Api", "BaseUrl", errors, GatewayConfigRules.IsValidBaseUrl, "Api:BaseUrl không hợp lệ.");
        var serviceKey = ReadString(document, "Api", "ServiceKey");
        if (string.IsNullOrWhiteSpace(serviceKey))
        {
            errors.Add("Thiếu cấu hình Api:ServiceKey.");
        }

        RequireText(document, "Reader", "ReaderId", errors, GatewayConfigRules.IsValidReaderId, "Reader:ReaderId không hợp lệ.");
        RequireText(document, "Reader", "Host", errors, GatewayConfigRules.IsValidHost, "Reader:Host không hợp lệ.");

        if (!TryReadInt(document, "Reader", "Port", out var port, out var portError))
        {
            errors.Add(portError ?? "Reader:Port phải là số nguyên.");
        }
        else if (port is int configuredPort && !GatewayConfigRules.IsValidPort(configuredPort))
        {
            errors.Add("Reader:Port phải từ 1 đến 65535.");
        }

        if (!TryReadInt(document, "Reader", "PollIntervalMs", out var poll, out var pollError))
        {
            errors.Add(pollError ?? "Reader:PollIntervalMs phải là số nguyên.");
        }
        else if (poll is < 1)
        {
            errors.Add("Reader:PollIntervalMs phải lớn hơn 0.");
        }

        if (!TryReadInt(document, "Reader", "RepeatSuppressSeconds", out var suppress, out var suppressError))
        {
            errors.Add(suppressError ?? "Reader:RepeatSuppressSeconds phải là số nguyên.");
        }
        else if (suppress is < 0)
        {
            errors.Add("Reader:RepeatSuppressSeconds không được âm.");
        }

        return errors;
    }

    public static bool TryReadIdentity(string path, out string readerId, out string host, out int port)
    {
        readerId = "";
        host = "";
        port = 0;
        try
        {
            var document = ReadObject(path);
            readerId = ReadString(document, "Reader", "ReaderId") ?? "";
            host = ReadString(document, "Reader", "Host") ?? "";
            port = ReadInt(document, "Reader", "Port") ?? 0;
            return readerId.Length > 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string? ReadString(JsonObject document, string section, string name)
    {
        var node = FindNode(document, section, name);
        if (node is not JsonValue value || !value.TryGetValue<string>(out var text))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(text) ? "" : text.Trim();
    }

    public static int? ReadInt(JsonObject document, string section, string name)
    {
        if (!TryReadInt(document, section, name, out var number, out var error))
        {
            throw new InvalidOperationException(error);
        }

        return number;
    }

    public static int? ReadOptionalInt(JsonObject document, string section, string name) =>
        TryReadInt(document, section, name, out var number, out _) ? number : null;

    public static void SetString(JsonObject document, string section, string name, string value)
    {
        var child = GetOrAddSection(document, section);
        var key = FindKey(child, name) ?? name;
        child[key] = value;
    }

    public static void SetInt(JsonObject document, string section, string name, int value)
    {
        var child = GetOrAddSection(document, section);
        var key = FindKey(child, name) ?? name;
        child[key] = value;
    }

    private static GatewayRuntimeOptions Bind(JsonObject document, string path)
    {
        var errors = Validate(document);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"Cấu hình không hợp lệ: {path}{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
        }

        var port = ReadInt(document, "Reader", "Port") ?? GatewayConfigRules.DefaultPort;
        var pollMs = ReadInt(document, "Reader", "PollIntervalMs") ?? DefaultPollIntervalMs;
        var suppressSeconds = ReadInt(document, "Reader", "RepeatSuppressSeconds") ?? DefaultRepeatSuppressSeconds;
        var timingPath = ReadString(document, "Api", "TimingReadsPath");
        var readRequestsPath = ReadString(document, "Api", "ReadRequestsPath");
        return new GatewayRuntimeOptions(
            ReadString(document, "Api", "BaseUrl") ?? "",
            ReadString(document, "Api", "ServiceKey") ?? "",
            string.IsNullOrWhiteSpace(timingPath) ? DefaultTimingReadsPath : timingPath,
            string.IsNullOrWhiteSpace(readRequestsPath) ? DefaultReadRequestsPath : readRequestsPath,
            ReadString(document, "Reader", "ReaderId") ?? "",
            ReadString(document, "Reader", "Host") ?? "",
            port,
            TimeSpan.FromMilliseconds(pollMs),
            suppressSeconds);
    }

    private static void RequireText(
        JsonObject document,
        string section,
        string name,
        List<string> errors,
        Func<string, bool> validate,
        string invalidMessage)
    {
        var value = ReadString(document, section, name);
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"Thiếu cấu hình {section}:{name}.");
            return;
        }

        if (!validate(value))
        {
            errors.Add(invalidMessage);
        }
    }

    private static bool TryReadInt(JsonObject document, string section, string name, out int? number, out string? error)
    {
        number = null;
        error = null;
        var node = FindNode(document, section, name);
        if (node is null)
        {
            return true;
        }

        if (node is JsonValue value)
        {
            if (value.TryGetValue<int>(out var integer))
            {
                number = integer;
                return true;
            }

            if (value.TryGetValue<long>(out var wide) && wide is >= int.MinValue and <= int.MaxValue)
            {
                number = (int)wide;
                return true;
            }

            if (value.TryGetValue<string>(out var text)
                && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                number = parsed;
                return true;
            }
        }

        error = $"Cấu hình {section}:{name} phải là số nguyên.";
        return false;
    }

    private static JsonNode? FindNode(JsonObject document, string section, string name)
    {
        var sectionKey = FindKey(document, section);
        if (sectionKey is null || document[sectionKey] is not JsonObject child)
        {
            return null;
        }

        var key = FindKey(child, name);
        return key is null ? null : child[key];
    }

    private static JsonObject Merge(JsonObject? baseline, JsonObject overlay)
    {
        var result = baseline is null ? new JsonObject() : (JsonObject)baseline.DeepClone();
        CopyOnto(result, overlay);
        return result;
    }

    private static void CopyOnto(JsonObject target, JsonObject overlay)
    {
        foreach (var property in overlay)
        {
            var key = FindKey(target, property.Key) ?? property.Key;
            if (property.Value is JsonObject overlayObject && target[key] is JsonObject targetObject)
            {
                CopyOnto(targetObject, overlayObject);
                continue;
            }

            target[key] = property.Value?.DeepClone();
        }
    }

    private static JsonObject GetOrAddSection(JsonObject document, string name)
    {
        var key = FindKey(document, name);
        if (key is not null && document[key] is JsonObject existing)
        {
            return existing;
        }

        var created = new JsonObject();
        document[key ?? name] = created;
        return created;
    }

    private static string? FindKey(JsonObject document, string name)
    {
        foreach (var property in document)
        {
            if (string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Key;
            }
        }

        return null;
    }

    private static string InstanceName(string targetPath) =>
        Path.GetFileNameWithoutExtension(targetPath).ToLowerInvariant();
}
