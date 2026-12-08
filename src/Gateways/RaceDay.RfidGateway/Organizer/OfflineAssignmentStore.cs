using System.Text.Json;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public static class OfflineAssignmentStatus
{
    public const string SavedLocal = "savedLocal";
    public const string ServerConfirmed = "serverConfirmed";
    public const string Conflict = "conflict";
}

public enum OfflineAssignmentOutcome
{
    SavedLocal,
    ServerConfirmed,
    Conflict,
    WriteFailed
}

public sealed class OfflineAssignment
{
    public Guid EventId { get; set; }
    public Guid DistanceId { get; set; }
    public Guid RegistrationId { get; set; }
    public string BibNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Epc { get; set; } = "";
    public string ReaderId { get; set; } = "";
    public DateTime ConfirmedAtUtc { get; set; }
    public string Status { get; set; } = OfflineAssignmentStatus.SavedLocal;
    public string? ConflictReason { get; set; }
    public string? ServerEpc { get; set; }
    public DateTime? LastLookupUtc { get; set; }
}

public sealed record OfflineAssignmentResult(
    OfflineAssignmentOutcome Outcome,
    OfflineAssignment? Assignment,
    string Message);

/// <summary>
/// Ánh xạ EPC–BIB dưới offline\...\assignments\. Một registration một file.
/// </summary>
public sealed class OfflineAssignmentStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    private readonly Action<string, string> _write;

    public OfflineAssignmentStore(string? root = null, Action<string, string>? write = null)
    {
        Root = Path.GetFullPath(root ?? OfflineBibPaths.Root());
        _write = write ?? GatewayConfigStore.SaveAtomic;
    }

    public string Root { get; }

    public OfflineAssignmentResult Confirm(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        string? bibNumber,
        string? fullName,
        string? epc,
        string? readerId,
        DateTime confirmedAtUtc)
    {
        if (!EpcText.TryNormalize(epc, out var normalized))
        {
            return new OfflineAssignmentResult(OfflineAssignmentOutcome.WriteFailed, null, "EPC không hợp lệ.");
        }

        if (!TryDirectory(baseUrl, organizerId, eventId, out var directory, out var error))
        {
            return new OfflineAssignmentResult(OfflineAssignmentOutcome.WriteFailed, null, error ?? "Không ghi được ánh xạ.");
        }

        if (registrationId == Guid.Empty || string.IsNullOrWhiteSpace(bibNumber))
        {
            return new OfflineAssignmentResult(OfflineAssignmentOutcome.WriteFailed, null, "Thiếu đăng ký hoặc BIB.");
        }

        lock (_gate)
        {
            var all = ReadAll(directory);
            var byRegistration = all.FirstOrDefault(item => item.RegistrationId == registrationId);
            var byEpc = all.FirstOrDefault(item =>
                item.RegistrationId != registrationId
                && string.Equals(item.Epc, normalized, StringComparison.OrdinalIgnoreCase));
            if (byEpc is not null)
            {
                return new OfflineAssignmentResult(
                    OfflineAssignmentOutcome.Conflict,
                    byEpc,
                    $"EPC {normalized} đang thuộc BIB {byEpc.BibNumber}. Giữ bản đã lưu, không ghi đè.");
            }

            if (byRegistration is not null && !string.Equals(byRegistration.Epc, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return new OfflineAssignmentResult(
                    OfflineAssignmentOutcome.Conflict,
                    byRegistration,
                    $"BIB {byRegistration.BibNumber} đang gắn EPC {byRegistration.Epc}. Giữ bản đã lưu, không ghi đè.");
            }

            if (byRegistration is not null)
            {
                return new OfflineAssignmentResult(
                    byRegistration.Status == OfflineAssignmentStatus.ServerConfirmed
                        ? OfflineAssignmentOutcome.ServerConfirmed
                        : byRegistration.Status == OfflineAssignmentStatus.Conflict
                            ? OfflineAssignmentOutcome.Conflict
                            : OfflineAssignmentOutcome.SavedLocal,
                    byRegistration,
                    byRegistration.Status == OfflineAssignmentStatus.ServerConfirmed
                        ? "Server đã xác nhận cặp này."
                        : byRegistration.Status == OfflineAssignmentStatus.Conflict
                            ? byRegistration.ConflictReason ?? "Xung đột cần xử lý."
                            : "Đã lưu trên máy.");
            }

            var created = new OfflineAssignment
            {
                EventId = eventId,
                DistanceId = distanceId,
                RegistrationId = registrationId,
                BibNumber = bibNumber.Trim(),
                FullName = (fullName ?? "").Trim(),
                Epc = normalized,
                ReaderId = (readerId ?? "").Trim(),
                ConfirmedAtUtc = ToUtc(confirmedAtUtc),
                Status = OfflineAssignmentStatus.SavedLocal
            };
            var path = Path.Combine(directory, registrationId.ToString("D") + ".json");
            try
            {
                _write(path, JsonSerializer.Serialize(created, Json) + Environment.NewLine);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                TryDelete(path);
                return new OfflineAssignmentResult(
                    OfflineAssignmentOutcome.WriteFailed,
                    null,
                    $"Không ghi được ánh xạ vào '{path}'. {ex.Message}");
            }

            return new OfflineAssignmentResult(OfflineAssignmentOutcome.SavedLocal, created, "Đã lưu trên máy.");
        }
    }

    public void NoteLookup(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Guid registrationId,
        string? serverEpc,
        bool serverHasRow,
        DateTime utcNow)
    {
        if (!TryDirectory(baseUrl, organizerId, eventId, out var directory, out _))
        {
            return;
        }

        lock (_gate)
        {
            var current = ReadAll(directory).FirstOrDefault(item => item.RegistrationId == registrationId);
            if (current is null)
            {
                return;
            }

            current.LastLookupUtc = ToUtc(utcNow);
            if (!serverHasRow)
            {
                if (current.Status != OfflineAssignmentStatus.Conflict)
                {
                    current.Status = OfflineAssignmentStatus.SavedLocal;
                }

                Rewrite(directory, current);
                return;
            }

            if (!EpcText.TryNormalize(serverEpc, out var normalized))
            {
                Rewrite(directory, current);
                return;
            }

            if (string.Equals(current.Epc, normalized, StringComparison.OrdinalIgnoreCase))
            {
                current.Status = OfflineAssignmentStatus.ServerConfirmed;
                current.ConflictReason = null;
                current.ServerEpc = normalized;
            }
            else
            {
                current.Status = OfflineAssignmentStatus.Conflict;
                current.ServerEpc = normalized;
                current.ConflictReason = $"Server đang gắn EPC {normalized} cho BIB {current.BibNumber}. Bản trên máy vẫn là {current.Epc}.";
            }

            Rewrite(directory, current);
        }
    }

    public bool NoteMatched(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Guid registrationId,
        string? serverEpc)
    {
        if (!EpcText.TryNormalize(serverEpc, out var normalized))
        {
            return false;
        }

        return Update(baseUrl, organizerId, eventId, registrationId, current =>
        {
            if (current.EventId != eventId
                || current.RegistrationId != registrationId
                || !string.Equals(current.Epc, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            current.Status = OfflineAssignmentStatus.ServerConfirmed;
            current.ConflictReason = null;
            current.ServerEpc = normalized;
            current.LastLookupUtc = DateTime.UtcNow;
            return true;
        });
    }

    public bool NoteConflict(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Guid registrationId,
        string? reason)
    {
        return Update(baseUrl, organizerId, eventId, registrationId, current =>
        {
            if (current.EventId != eventId || current.RegistrationId != registrationId)
            {
                return false;
            }

            if (current.Status == OfflineAssignmentStatus.ServerConfirmed)
            {
                return false;
            }

            current.Status = OfflineAssignmentStatus.Conflict;
            current.ConflictReason = string.IsNullOrWhiteSpace(reason)
                ? "Xung đột cần xử lý."
                : reason.Trim();
            current.LastLookupUtc = DateTime.UtcNow;
            return true;
        });
    }

    public IReadOnlyList<OfflineAssignment> List(string? baseUrl, Guid organizerId, Guid? eventId = null)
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

        var rows = new List<OfflineAssignment>();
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

                rows.AddRange(ReadAll(Path.Combine(eventDirectory, "assignments")));
            }
        }

        return rows.OrderBy(item => item.BibNumber, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string? RejectStart(
        bool scanBusy,
        string? profileBaseUrl,
        string rosterBaseUrl,
        Guid? profileEventId,
        Guid rosterEventId)
    {
        if (scanBusy)
        {
            return AssignmentSessionPolicy.ScanBusyMessage;
        }

        if (!OfflineEnvironmentKey.TryCreate(profileBaseUrl, out var profileKey)
            || !OfflineEnvironmentKey.TryCreate(rosterBaseUrl, out var rosterKey)
            || !string.Equals(profileKey, rosterKey, StringComparison.Ordinal))
        {
            return "File cấu hình đầu đọc thuộc môi trường WebAPI khác với danh sách BIB đã lưu.";
        }

        if (profileEventId is Guid other && other != Guid.Empty && other != rosterEventId)
        {
            return "Profile đầu đọc đang thuộc giải khác. Không mở gán EPC.";
        }

        return null;
    }

    private bool Update(
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Guid registrationId,
        Func<OfflineAssignment, bool> change)
    {
        if (!TryDirectory(baseUrl, organizerId, eventId, out var directory, out _))
        {
            return false;
        }

        lock (_gate)
        {
            var current = ReadAll(directory).FirstOrDefault(item => item.RegistrationId == registrationId);
            if (current is null || !change(current))
            {
                return false;
            }

            Rewrite(directory, current);
            return true;
        }
    }

    private void Rewrite(string directory, OfflineAssignment row)
    {
        var path = Path.Combine(directory, row.RegistrationId.ToString("D") + ".json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        _write(temp, JsonSerializer.Serialize(row, Json) + Environment.NewLine);
        if (File.Exists(path))
        {
            File.Replace(temp, path, path + ".bak", ignoreMetadataErrors: true);
            TryDelete(path + ".bak");
        }
        else
        {
            File.Move(temp, path);
        }
    }

    private bool TryDirectory(string? baseUrl, Guid organizerId, Guid eventId, out string directory, out string? error)
    {
        directory = "";
        error = null;
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key) || organizerId == Guid.Empty || eventId == Guid.Empty)
        {
            error = "Không ghi được ánh xạ. Thiếu môi trường, người tổ chức hoặc giải.";
            return false;
        }

        directory = Path.Combine(Root, key, organizerId.ToString("D"), eventId.ToString("D"), "assignments");
        return true;
    }

    private static List<OfflineAssignment> ReadAll(string directory)
    {
        var rows = new List<OfflineAssignment>();
        if (!Directory.Exists(directory))
        {
            return rows;
        }

        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            if (Path.GetFileName(path).Contains(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var row = JsonSerializer.Deserialize<OfflineAssignment>(File.ReadAllText(path), Json);
                if (row is null || row.RegistrationId == Guid.Empty || string.IsNullOrWhiteSpace(row.Epc) || string.IsNullOrWhiteSpace(row.BibNumber))
                {
                    continue;
                }

                rows.Add(row);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

        return rows;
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
