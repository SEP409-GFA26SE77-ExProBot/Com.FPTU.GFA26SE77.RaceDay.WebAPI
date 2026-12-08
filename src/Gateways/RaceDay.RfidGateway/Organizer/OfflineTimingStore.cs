using System.Text.Json;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public static class OfflineTimingStatus
{
    public const string Pending = "pending";
    public const string ServerConfirmed = "serverConfirmed";
    public const string WaitingForMap = "waitingForMap";
    public const string Blocked = "blocked";
    public const string Suppressed = "suppressedLocal";
}

public sealed record OfflineTimingScope(
    string BaseUrl,
    Guid OrganizerId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string ReaderId);

public sealed class OfflineTimingLap
{
    public Guid ReadId { get; set; }
    public Guid EventId { get; set; }
    public Guid DistanceId { get; set; }
    public Guid CheckpointId { get; set; }
    public string ReaderId { get; set; } = "";
    public string Epc { get; set; } = "";
    public string TagScheme { get; set; } = "EPC";
    public DateTime ObservedAtUtc { get; set; }
    public string TimestampSource { get; set; } = TimestampSources.GatewayClock;
    public Guid? RegistrationId { get; set; }
    public string? BibNumber { get; set; }
    public string Status { get; set; } = OfflineTimingStatus.Pending;
    public string? Reason { get; set; }
    public DateTime? RetryAfterUtc { get; set; }
    public string? ServerOutcome { get; set; }
    public string? MapSource { get; set; }
}

public sealed record OfflineTimingCounts(int OnDisk, int Pending, int Confirmed, int NeedsAttention);

public sealed record OfflineTimingRecordResult(OfflineCaptureStatus Status, OfflineTimingLap? Lap, string? Message);

/// <summary>
/// Mỗi lượt một file trong offline\&lt;môi trường&gt;\&lt;organizer&gt;\&lt;giải&gt;\timing\.
/// Khóa lần đầu sống trong file, không phụ thuộc cửa sổ 15 giây trên RAM.
/// </summary>
public sealed class OfflineTimingStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly object _gate = new();
    private readonly Action<string, string> _write;

    public OfflineTimingStore(string? root = null, Action<string, string>? write = null)
    {
        Root = Path.GetFullPath(root ?? OfflineBibPaths.Root());
        _write = write ?? GatewayConfigStore.SaveAtomic;
    }

    public string Root { get; }

    public OfflineTimingRecordResult Record(
        OfflineTimingScope scope,
        string epc,
        DateTime observedAtUtc,
        string timestampSource)
    {
        if (!TryNormalizeEpc(epc, out var normalized) || observedAtUtc == default)
        {
            return new OfflineTimingRecordResult(OfflineCaptureStatus.NotRecording, null, "Lượt không có EPC hoặc thời điểm.");
        }

        if (!TryDirectory(scope, out var directory, out var error))
        {
            return new OfflineTimingRecordResult(
                OfflineCaptureStatus.WriteFailed,
                null,
                error ?? "Không ghi được timing.");
        }

        lock (_gate)
        {
            var existing = ReadAll(directory);
            var held = FirstHeld(existing, scope.CheckpointId, normalized, registrationId: null);
            if (held is not null)
            {
                return new OfflineTimingRecordResult(OfflineCaptureStatus.Duplicate, held, null);
            }

            var lap = new OfflineTimingLap
            {
                ReadId = Guid.NewGuid(),
                EventId = scope.EventId,
                DistanceId = scope.DistanceId,
                CheckpointId = scope.CheckpointId,
                ReaderId = scope.ReaderId.Trim(),
                Epc = normalized,
                TagScheme = "EPC",
                ObservedAtUtc = ToUtc(observedAtUtc),
                TimestampSource = string.IsNullOrWhiteSpace(timestampSource)
                    ? TimestampSources.GatewayClock
                    : timestampSource.Trim(),
                Status = OfflineTimingStatus.Pending
            };
            var path = LapPath(directory, lap.ReadId);
            try
            {
                _write(path, Serialize(lap));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                TryDelete(path);
                return new OfflineTimingRecordResult(
                    OfflineCaptureStatus.WriteFailed,
                    null,
                    $"Không ghi được danh sách timing vào '{path}'. Checkpoint {scope.CheckpointId:D}. {ex.Message}");
            }

            return new OfflineTimingRecordResult(OfflineCaptureStatus.Saved, lap, null);
        }
    }

    public void RememberRegistration(
        OfflineTimingScope scope,
        Guid readId,
        Guid registrationId,
        string? bibNumber)
    {
        if (registrationId == Guid.Empty || !TryDirectory(scope, out var directory, out _))
        {
            return;
        }

        lock (_gate)
        {
            var laps = ReadAll(directory);
            var lap = laps.FirstOrDefault(item => item.ReadId == readId);
            if (lap is null || lap.Status == OfflineTimingStatus.Suppressed)
            {
                return;
            }

            var earlier = laps.FirstOrDefault(item =>
                item.ReadId != readId
                && item.CheckpointId == lap.CheckpointId
                && item.RegistrationId == registrationId
                && IsHeld(item)
                && item.ObservedAtUtc <= lap.ObservedAtUtc);
            lap.RegistrationId = registrationId;
            lap.BibNumber = CleanBib(bibNumber);
            if (earlier is not null)
            {
                lap.Status = OfflineTimingStatus.Suppressed;
                lap.Reason = "Đã có lượt trước của vận động viên này tại checkpoint.";
            }

            TryRewrite(directory, lap);
        }
    }

    public void MarkServerConfirmed(OfflineTimingScope scope, Guid readId, string outcome)
    {
        Update(scope, readId, lap =>
        {
            lap.Status = OfflineTimingStatus.ServerConfirmed;
            lap.ServerOutcome = outcome;
            lap.Reason = null;
            lap.RetryAfterUtc = null;
        });
    }

    public void MarkWaitingForMap(OfflineTimingScope scope, Guid readId, string reason, DateTime retryAfterUtc)
    {
        Update(scope, readId, lap =>
        {
            if (lap.Status == OfflineTimingStatus.ServerConfirmed)
            {
                return;
            }

            lap.Status = OfflineTimingStatus.WaitingForMap;
            lap.Reason = TrimReason(reason);
            lap.RetryAfterUtc = ToUtc(retryAfterUtc);
        });
    }

    public void MarkBlocked(OfflineTimingScope scope, Guid readId, string reason)
    {
        Update(scope, readId, lap =>
        {
            if (lap.Status == OfflineTimingStatus.ServerConfirmed)
            {
                return;
            }

            lap.Status = OfflineTimingStatus.Blocked;
            lap.Reason = TrimReason(reason);
            lap.RetryAfterUtc = null;
        });
    }

    public void MarkSuppressed(OfflineTimingScope scope, Guid readId, string reason)
    {
        Update(scope, readId, lap =>
        {
            if (lap.Status == OfflineTimingStatus.ServerConfirmed)
            {
                return;
            }

            lap.Status = OfflineTimingStatus.Suppressed;
            lap.Reason = TrimReason(reason);
        });
    }

    public void NoteMap(
        OfflineTimingScope scope,
        Guid readId,
        string? bibNumber,
        string? mapSource,
        string status,
        string? reason,
        DateTime? retryAfterUtc)
    {
        Update(scope, readId, lap =>
        {
            if (lap.Status == OfflineTimingStatus.ServerConfirmed)
            {
                return;
            }

            lap.BibNumber = string.IsNullOrWhiteSpace(bibNumber) ? lap.BibNumber : bibNumber.Trim();
            lap.MapSource = mapSource;
            lap.Status = status;
            lap.Reason = string.IsNullOrWhiteSpace(reason) ? null : TrimReason(reason);
            lap.RetryAfterUtc = retryAfterUtc;
        });
    }

    public IReadOnlyList<OfflineTimingLap> List(string? baseUrl, Guid organizerId, Guid? eventId = null)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key) || organizerId == Guid.Empty)
        {
            return [];
        }

        var organizerDirectory = Path.Combine(Root, key, organizerId.ToString("D"));
        if (!Directory.Exists(organizerDirectory))
        {
            return [];
        }

        var laps = new List<OfflineTimingLap>();
        lock (_gate)
        {
            foreach (var eventDirectory in Directory.EnumerateDirectories(organizerDirectory))
        {
            if (!Guid.TryParse(Path.GetFileName(eventDirectory), out var id))
            {
                continue;
            }

            if (eventId is Guid wanted && wanted != id)
            {
                continue;
            }

            laps.AddRange(ReadAll(Path.Combine(eventDirectory, "timing")));
            }
        }

        return laps
            .OrderBy(item => item.ObservedAtUtc)
            .ThenBy(item => item.ReadId)
            .ToList();
    }

    public IReadOnlyList<OfflineTimingLap> Due(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        string readerId,
        DateTime utcNow)
    {
        var now = ToUtc(utcNow);
        return List(baseUrl, organizerId, eventId)
            .Where(item => string.Equals(item.ReaderId, readerId.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(item => item.Status == OfflineTimingStatus.Pending
                || (item.Status == OfflineTimingStatus.WaitingForMap
                    && (item.RetryAfterUtc is null || item.RetryAfterUtc <= now)))
            .ToList();
    }

    public OfflineTimingCounts Count(string? baseUrl, Guid organizerId, Guid? eventId = null)
    {
        var laps = List(baseUrl, organizerId, eventId);
        return new OfflineTimingCounts(
            laps.Count,
            laps.Count(item => item.Status == OfflineTimingStatus.Pending),
            laps.Count(item => item.Status == OfflineTimingStatus.ServerConfirmed),
            laps.Count(item => item.Status is OfflineTimingStatus.WaitingForMap or OfflineTimingStatus.Blocked));
    }

    private void Update(OfflineTimingScope scope, Guid readId, Action<OfflineTimingLap> change)
    {
        if (!TryDirectory(scope, out var directory, out _))
        {
            return;
        }

        lock (_gate)
        {
            var lap = ReadAll(directory).FirstOrDefault(item => item.ReadId == readId);
            if (lap is null)
            {
                return;
            }

            change(lap);
            TryRewrite(directory, lap);
        }
    }

    private void TryRewrite(string directory, OfflineTimingLap lap)
    {
        var path = LapPath(directory, lap.ReadId);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            _write(temp, Serialize(lap));
            if (File.Exists(path))
            {
                File.Replace(temp, path, destinationBackupFileName: path + ".bak", ignoreMetadataErrors: true);
                TryDelete(path + ".bak");
            }
            else
            {
                File.Move(temp, path);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            TryDelete(temp);
            throw new OfflineBibWriteException(path, ex);
        }
    }

    private static OfflineTimingLap? FirstHeld(
        IReadOnlyList<OfflineTimingLap> laps,
        Guid checkpointId,
        string epc,
        Guid? registrationId)
    {
        return laps
            .Where(item => item.CheckpointId == checkpointId && IsHeld(item))
            .Where(item =>
                (registrationId is Guid id && id != Guid.Empty && item.RegistrationId == id)
                || string.Equals(item.Epc, epc, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.ObservedAtUtc)
            .ThenBy(item => item.ReadId)
            .FirstOrDefault();
    }

    private static bool IsHeld(OfflineTimingLap lap) =>
        lap.Status is OfflineTimingStatus.Pending
            or OfflineTimingStatus.ServerConfirmed
            or OfflineTimingStatus.WaitingForMap
            or OfflineTimingStatus.Blocked
            or OfflineTimingStatus.Suppressed;

    private List<OfflineTimingLap> ReadAll(string directory)
    {
        var laps = new List<OfflineTimingLap>();
        if (!Directory.Exists(directory))
        {
            return laps;
        }

        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var name = Path.GetFileName(path);
            if (name.Contains(".tmp", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var lap = JsonSerializer.Deserialize<OfflineTimingLap>(File.ReadAllText(path), Json);
                if (lap is null || lap.ReadId == Guid.Empty || string.IsNullOrWhiteSpace(lap.Epc) || lap.ObservedAtUtc == default)
                {
                    continue;
                }

                if (lap.BibNumber is not null && lap.BibNumber.Trim().Length == 0)
                {
                    lap.BibNumber = null;
                }

                laps.Add(lap);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

        return laps;
    }

    private bool TryDirectory(OfflineTimingScope scope, out string directory, out string? error)
    {
        directory = "";
        error = null;
        if (!OfflineEnvironmentKey.TryCreate(scope.BaseUrl, out var key)
            || scope.OrganizerId == Guid.Empty
            || scope.EventId == Guid.Empty
            || scope.CheckpointId == Guid.Empty
            || string.IsNullOrWhiteSpace(scope.ReaderId))
        {
            error = $"Không ghi được timing. Checkpoint {scope.CheckpointId:D}. Thiếu môi trường, người tổ chức, giải hoặc đầu đọc.";
            return false;
        }

        directory = Path.Combine(Root, key, scope.OrganizerId.ToString("D"), scope.EventId.ToString("D"), "timing");
        return true;
    }

    private static string LapPath(string directory, Guid readId) =>
        Path.Combine(directory, readId.ToString("D") + ".json");

    private static string Serialize(OfflineTimingLap lap) =>
        JsonSerializer.Serialize(lap, Json) + Environment.NewLine;

    private static bool TryNormalizeEpc(string? epc, out string normalized) =>
        EpcText.TryNormalize(epc, out normalized);

    private static string? CleanBib(string? bib) =>
        string.IsNullOrWhiteSpace(bib) ? null : bib.Trim();

    private static string TrimReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return "Cần xử lý.";
        }

        var compact = reason.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (compact.Contains("ServiceKey", StringComparison.OrdinalIgnoreCase)
            || compact.Contains("accessToken", StringComparison.OrdinalIgnoreCase)
            || compact.Contains("X-Service-Key", StringComparison.OrdinalIgnoreCase))
        {
            return "Máy chủ từ chối lượt này.";
        }

        return compact.Length > 180 ? compact[..180] : compact;
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
