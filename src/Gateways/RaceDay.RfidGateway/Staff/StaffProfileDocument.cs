using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Staff;

public sealed record StaffProfile(
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string EventName,
    string CheckpointName,
    string StationId,
    string ReaderId,
    string Host,
    int Port,
    int PollIntervalMs,
    int RepeatSuppressSeconds)
{
    public bool EndpointReady =>
        GatewayConfigRules.IsValidHost(Host) && GatewayConfigRules.IsValidPort(Port);
}

public static class StaffProfileDocument
{
    public const string ProfileValue = "staff";

    private static readonly string[] Allowed =
    [
        "Profile",
        "EventId",
        "DistanceId",
        "CheckpointId",
        "EventName",
        "CheckpointName",
        "StationId",
        "ReaderId",
        "Reader"
    ];

    private static readonly string[] ReaderFields = ["Host", "Port", "PollIntervalMs", "RepeatSuppressSeconds"];

    public static bool IsStaff(JsonObject document)
        => string.Equals(Read(document, "Profile"), ProfileValue, StringComparison.OrdinalIgnoreCase);

    public static JsonObject Create(StaffProfile profile)
    {
        var reader = new JsonObject
        {
            ["Host"] = profile.Host ?? "",
            ["Port"] = profile.Port,
            ["PollIntervalMs"] = profile.PollIntervalMs,
            ["RepeatSuppressSeconds"] = profile.RepeatSuppressSeconds
        };
        return new JsonObject
        {
            ["Profile"] = ProfileValue,
            ["EventId"] = profile.EventId.ToString("D"),
            ["DistanceId"] = profile.DistanceId.ToString("D"),
            ["CheckpointId"] = profile.CheckpointId.ToString("D"),
            ["EventName"] = profile.EventName ?? "",
            ["CheckpointName"] = profile.CheckpointName ?? "",
            ["StationId"] = profile.StationId ?? "",
            ["ReaderId"] = profile.ReaderId ?? "",
            ["Reader"] = reader
        };
    }

    public static bool TryLoad(JsonObject document, out StaffProfile profile, out string error)
    {
        profile = Empty();
        foreach (var property in document)
        {
            if (!Allowed.Contains(property.Key, StringComparer.Ordinal))
            {
                error = "Hồ sơ Staff chứa trường không được phép.";
                return false;
            }
        }

        if (!IsStaff(document))
        {
            error = "File không phải hồ sơ Staff.";
            return false;
        }

        if (document["Reader"] is not JsonObject reader)
        {
            error = "Hồ sơ Staff thiếu mục Reader.";
            return false;
        }

        foreach (var property in reader)
        {
            if (!ReaderFields.Contains(property.Key, StringComparer.Ordinal))
            {
                error = "Hồ sơ Staff chứa trường đầu đọc không được phép.";
                return false;
            }
        }

        if (!Guid.TryParse(Read(document, "EventId"), out var eventId)
            || !Guid.TryParse(Read(document, "DistanceId"), out var distanceId)
            || !Guid.TryParse(Read(document, "CheckpointId"), out var checkpointId)
            || string.IsNullOrWhiteSpace(Read(document, "ReaderId")))
        {
            error = "Hồ sơ Staff thiếu mã giải hoặc đầu đọc.";
            return false;
        }

        var port = ReadInt(reader, "Port") ?? 0;
        var poll = ReadInt(reader, "PollIntervalMs") ?? GatewayConfigLoader.DefaultPollIntervalMs;
        var suppress = ReadInt(reader, "RepeatSuppressSeconds") ?? GatewayConfigLoader.DefaultRepeatSuppressSeconds;
        profile = new StaffProfile(
            eventId,
            distanceId,
            checkpointId,
            Read(document, "EventName") ?? "",
            Read(document, "CheckpointName") ?? "",
            Read(document, "StationId") ?? "",
            Read(document, "ReaderId")!.Trim(),
            Read(reader, "Host") ?? "",
            port,
            poll,
            suppress);
        error = "";
        return true;
    }

    public static bool TryLoadFile(string path, out StaffProfile profile, out string error)
    {
        try
        {
            return TryLoad(GatewayConfigLoader.ReadObject(path), out profile, out error);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or System.Text.Json.JsonException)
        {
            profile = Empty();
            error = "Không đọc được hồ sơ Staff.";
            return false;
        }
    }

    public static ProfileSaveResult SaveNew(string path, StaffProfile profile)
    {
        if (File.Exists(path))
        {
            return new ProfileSaveResult(false, "File đã tồn tại. Hồ sơ Organizer không bị ghi đè.");
        }

        try
        {
            GatewayConfigStore.CreateExclusive(path, Create(profile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ProfileSaveResult(false, "Không tạo được hồ sơ Staff.");
        }

        return new ProfileSaveResult(true, "Đã lưu hồ sơ Staff.");
    }

    public static ProfileSaveResult SaveLocalEndpoint(string path, string host, int port, int pollIntervalMs, int repeatSuppressSeconds)
    {
        if (!TryLoadFile(path, out var profile, out var error))
        {
            return new ProfileSaveResult(false, error);
        }

        if (!string.IsNullOrWhiteSpace(host) && !GatewayConfigRules.IsValidHost(host))
        {
            return new ProfileSaveResult(false, "IP đầu đọc không hợp lệ.");
        }

        if (port != 0 && !GatewayConfigRules.IsValidPort(port))
        {
            return new ProfileSaveResult(false, "Cổng đầu đọc không hợp lệ.");
        }

        var updated = profile with
        {
            Host = host?.Trim() ?? "",
            Port = port,
            PollIntervalMs = pollIntervalMs < 1 ? GatewayConfigLoader.DefaultPollIntervalMs : pollIntervalMs,
            RepeatSuppressSeconds = repeatSuppressSeconds < 0 ? GatewayConfigLoader.DefaultRepeatSuppressSeconds : repeatSuppressSeconds
        };
        var failure = GatewayConfigStore.TrySave(path, Create(updated));
        return failure is null
            ? new ProfileSaveResult(true, "Đã lưu IP và cổng trên máy này.")
            : new ProfileSaveResult(false, "Không lưu được IP và cổng.");
    }

    private static StaffProfile Empty()
        => new(Guid.Empty, Guid.Empty, Guid.Empty, "", "", "", "", "", 0, 1200, 15);

    private static string? Read(JsonObject document, string name)
        => document[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static int? ReadInt(JsonObject document, string name)
        => document[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
}

public sealed record ProfileSaveResult(bool Saved, string Message);
