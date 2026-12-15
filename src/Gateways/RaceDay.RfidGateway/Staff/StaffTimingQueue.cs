using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Staff;

public sealed class StaffTimingLap
{
    public Guid ReadId { get; set; }
    public string ReaderId { get; set; } = "";
    public string TagScheme { get; set; } = "EPC";
    public string TagId { get; set; } = "";
    public DateTime ObservedAtUtc { get; set; }
    public DateTime LastAttemptUtc { get; set; }
    public string TimestampSource { get; set; } = TimestampSources.GatewayClock;
    public string Status { get; set; } = StaffLapStatus.Pending;
}

public static class StaffLapStatus
{
    public const string Pending = "Pending";
    public const string Sent = "Sent";
    public const string Blocked = "Blocked";
    public const string WaitingForMap = "WaitingForMap";
    public const string Rejected = "Rejected";

    public static bool IsHeld(string? status) =>
        status is Pending or Sent or Blocked or WaitingForMap or Rejected;
}

public sealed record StaffQueueScope(
    string BaseUrl,
    Guid UserId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string ReaderId);

public sealed record StaffAppendResult(bool Created, StaffTimingLap? Lap, string? Problem);

/// <summary>
/// One JSON file per read. The first durable lap for an EPC at a checkpoint is kept.
/// A failed write stays in memory with the same ReadId until a later retry succeeds.
/// Corrupt files stay on disk and do not hide the other laps.
/// </summary>
public sealed class StaffTimingQueue
{
    private const string HoldFileName = "block-holds.json";
    private const string GrantFileName = "staff-grant.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    private readonly Dictionary<string, Dictionary<string, StaffTimingLap>> _held = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StaffTimingLap> _unpersisted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _blockHolds = [];
    private readonly HashSet<string> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _holdsUnreadable = new(StringComparer.OrdinalIgnoreCase);

    public StaffTimingQueue(string root)
    {
        Root = root;
    }

    public string Root { get; }
    public List<string> CorruptFiles { get; } = [];
    public int UnpersistedCount
    {
        get
        {
            lock (_gate)
            {
                return _unpersisted.Count;
            }
        }
    }

    public int HoldCount
    {
        get
        {
            lock (_gate)
            {
                return _blockHolds.Count;
            }
        }
    }

    public string? StorageProblem { get; private set; }

    public bool NeedsAttention
    {
        get
        {
            lock (_gate)
            {
                return _unpersisted.Count > 0 || _blockHolds.Count > 0 || StorageProblem is not null;
            }
        }
    }

    internal int FailNextWrites { get; set; }

    internal Exception? DirectoryFault { get; set; }

    internal Exception? GrantWriteFault { get; set; }

    internal Exception? HoldWriteFault { get; set; }

    internal Exception? HoldReadFault { get; set; }

    public bool IsSendSuppressed(Guid readId)
    {
        lock (_gate)
        {
            return _blockHolds.Contains(readId);
        }
    }

    public bool IsSendSuppressed(StaffQueueScope scope, Guid readId)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (Directory.Exists(directory))
            {
                Load(directory);
            }

            return _holdsUnreadable.Contains(directory) || _blockHolds.Contains(readId);
        }
    }

    public bool HasUnreadableHolds(StaffQueueScope scope)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (Directory.Exists(directory))
            {
                Load(directory);
            }

            return _holdsUnreadable.Contains(directory);
        }
    }

    public bool HasUnreadableHolds()
    {
        lock (_gate)
        {
            return _holdsUnreadable.Count > 0;
        }
    }

    public StaffAppendResult TryAppend(StaffQueueScope scope, string tagId, DateTime observedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(tagId) || observedAtUtc == default)
        {
            return new StaffAppendResult(false, null, "Lượt không có EPC hoặc thời điểm.");
        }

        var epc = tagId.Trim();
        var observed = AsUtc(observedAtUtc);
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (!TryCreateDirectory(directory))
            {
                var pendingKey = UnpersistedKey(directory, epc);
                if (_unpersisted.TryGetValue(pendingKey, out var kept))
                {
                    return new StaffAppendResult(false, kept, StorageProblem ?? "Không ghi được lượt xuống đĩa.");
                }

                if (_held.TryGetValue(directory, out var held) && held.TryGetValue(epc, out var onDisk))
                {
                    return new StaffAppendResult(false, onDisk, StorageProblem ?? "Không ghi được lượt xuống đĩa.");
                }

                var unsaved = new StaffTimingLap
                {
                    ReadId = Guid.NewGuid(),
                    ReaderId = scope.ReaderId.Trim(),
                    TagId = epc,
                    ObservedAtUtc = observed,
                    TimestampSource = TimestampSources.GatewayClock,
                    Status = StaffLapStatus.Pending
                };
                _unpersisted[pendingKey] = unsaved;
                return new StaffAppendResult(false, unsaved, StorageProblem ?? "Không ghi được lượt xuống đĩa.");
            }

            Load(directory);
            var key = UnpersistedKey(directory, epc);
            if (_held[directory].TryGetValue(epc, out var existing))
            {
                _unpersisted.Remove(key);
                return new StaffAppendResult(false, existing, null);
            }

            if (_unpersisted.TryGetValue(key, out var pending))
            {
                return FinishWrite(directory, key, epc, pending);
            }

            var lap = new StaffTimingLap
            {
                ReadId = Guid.NewGuid(),
                ReaderId = scope.ReaderId.Trim(),
                TagId = epc,
                ObservedAtUtc = observed,
                TimestampSource = TimestampSources.GatewayClock,
                Status = StaffLapStatus.Pending
            };
            return FinishWrite(directory, key, epc, lap);
        }
    }

    public int RetryUnpersisted()
    {
        lock (_gate)
        {
            var saved = 0;
            foreach (var pair in _unpersisted.ToArray())
            {
                var split = pair.Key.Split('\n', 2);
                if (split.Length != 2)
                {
                    continue;
                }

                var directory = split[0];
                if (!TryCreateDirectory(directory))
                {
                    continue;
                }

                Load(directory);
                if (_held.TryGetValue(directory, out var held) && held.ContainsKey(pair.Value.TagId))
                {
                    _unpersisted.Remove(pair.Key);
                    continue;
                }

                var before = pair.Value.ReadId;
                var result = FinishWrite(directory, pair.Key, pair.Value.TagId, pair.Value);
                if (result.Created && result.Lap?.ReadId == before)
                {
                    saved++;
                    if (result.Lap.Status == StaffLapStatus.Blocked)
                    {
                        _blockHolds.Remove(before);
                    }
                }
            }

            return saved;
        }
    }

    public IReadOnlyList<StaffTimingLap> List(StaffQueueScope scope, string? status = null)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            Load(directory);
            return _held[directory].Values
                .Where(lap => status is null || string.Equals(lap.Status, status, StringComparison.OrdinalIgnoreCase))
                .OrderBy(lap => lap.ObservedAtUtc)
                .ThenBy(lap => lap.ReadId)
                .ToArray();
        }
    }

    public bool NoteAttempt(StaffQueueScope scope, Guid readId, DateTime attemptedAtUtc)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (!Directory.Exists(directory))
            {
                return false;
            }

            Load(directory);
            var lap = _held[directory].Values.FirstOrDefault(item => item.ReadId == readId);
            if (lap is null)
            {
                return false;
            }

            var previous = lap.LastAttemptUtc;
            lap.LastAttemptUtc = AsUtc(attemptedAtUtc);
            if (TryReplace(directory, lap))
            {
                return true;
            }

            lap.LastAttemptUtc = previous;
            return false;
        }
    }

    public bool Mark(StaffQueueScope scope, Guid readId, string status)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            if (!Directory.Exists(directory))
            {
                return false;
            }

            Load(directory);
            var lap = _held[directory].Values.FirstOrDefault(item => item.ReadId == readId);
            if (lap is null)
            {
                return false;
            }

            if (lap.Status == StaffLapStatus.Blocked && !string.Equals(status, StaffLapStatus.Blocked, StringComparison.Ordinal))
            {
                return false;
            }

            var previous = lap.Status;
            lap.Status = status;
            if (TryReplace(directory, lap))
            {
                if (string.Equals(status, StaffLapStatus.Blocked, StringComparison.Ordinal))
                {
                    _blockHolds.Remove(readId);
                    WriteHolds(directory);
                }

                return true;
            }

            lap.Status = previous;
            return false;
        }
    }

    public int BlockPending(StaffQueueScope scope)
    {
        lock (_gate)
        {
            var directory = DirectoryFor(scope);
            TryCreateDirectory(directory);
            Load(directory);
            BlockUnpersisted(directory);
            var count = 0;
            if (_held.TryGetValue(directory, out var map))
            {
                foreach (var lap in map.Values.ToArray())
                {
                    if (lap.Status is not (StaffLapStatus.Pending or StaffLapStatus.WaitingForMap))
                    {
                        continue;
                    }

                    var previous = lap.Status;
                    lap.Status = StaffLapStatus.Blocked;
                    if (TryReplace(directory, lap))
                    {
                        _blockHolds.Remove(lap.ReadId);
                        count++;
                    }
                    else
                    {
                        lap.Status = previous;
                        _blockHolds.Add(lap.ReadId);
                    }
                }
            }

            WriteHolds(directory);
            return count;
        }
    }

    public int PersistRecoverable()
    {
        var saved = RetryUnpersisted();
        lock (_gate)
        {
            foreach (var pair in _held.ToArray())
            {
                foreach (var lap in pair.Value.Values.ToArray())
                {
                    if (!_blockHolds.Contains(lap.ReadId))
                    {
                        continue;
                    }

                    if (lap.Status == StaffLapStatus.Blocked)
                    {
                        _blockHolds.Remove(lap.ReadId);
                        saved++;
                        continue;
                    }

                    var previous = lap.Status;
                    lap.Status = StaffLapStatus.Blocked;
                    if (TryReplace(pair.Key, lap))
                    {
                        _blockHolds.Remove(lap.ReadId);
                        saved++;
                    }
                    else
                    {
                        lap.Status = previous;
                    }
                }

                WriteHolds(pair.Key);
            }

            if (_unpersisted.Count == 0 && _blockHolds.Count == 0 && _holdsUnreadable.Count == 0)
            {
                StorageProblem = null;
            }

            return saved;
        }
    }

    public IReadOnlyList<StaffQueueScope> ListConfirmedMarkers(string baseUrl, Guid userId)
    {
        lock (_gate)
        {
            var found = new List<StaffQueueScope>();
            if (!Directory.Exists(Root) || userId == Guid.Empty)
            {
                return found;
            }

            string[] files;
            try
            {
                files = Directory.EnumerateFiles(Root, GrantFileName, SearchOption.AllDirectories).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                NoteIo(ex);
                return found;
            }

            foreach (var path in files)
            {
                if (!TryReadMarker(path, out var scope) || !MarkerComplete(scope) || scope.UserId != userId || !SameBase(scope.BaseUrl, baseUrl))
                {
                    continue;
                }

                if (found.All(item => !SameMarker(item, scope)))
                {
                    found.Add(scope);
                }
            }

            return found;
        }
    }

    public bool HasConfirmedMarker(StaffQueueScope scope)
        => ListConfirmedMarkers(scope.BaseUrl, scope.UserId).Any(item => SameMarker(item, scope));

    public int RetryBlockHolds(StaffQueueScope scope)
    {
        Guid[] held;
        lock (_gate)
        {
            held = _blockHolds.ToArray();
        }

        var saved = 0;
        foreach (var readId in held)
        {
            if (Mark(scope, readId, StaffLapStatus.Blocked))
            {
                saved++;
            }
        }

        return saved;
    }

    public void RememberGrant(StaffQueueScope scope)
    {
        if (GrantWriteFault is Exception fault)
        {
            GrantWriteFault = null;
            NoteIo(fault);
            throw fault;
        }

        var document = scope with { ReaderId = scope.ReaderId.Trim() };
        if (!MarkerComplete(document))
        {
            var error = new IOException("Dấu phiên thiếu user, checkpoint hoặc reader.");
            NoteIo(error);
            throw error;
        }

        var directory = DirectoryFor(document);
        if (!TryCreateDirectory(directory))
        {
            throw new IOException(StorageProblem ?? "Không ghi được dấu phiên.");
        }

        var path = Path.Combine(directory, GrantFileName);
        var temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(document, Json));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            NoteIo(ex);
            throw;
        }
    }

    public bool TryReadGrant(out StaffQueueScope scope)
    {
        scope = new StaffQueueScope("", Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "");
        var path = GrantPath();
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<StaffQueueScope>(File.ReadAllText(path), Json);
            if (loaded is null || loaded.UserId == Guid.Empty || loaded.CheckpointId == Guid.Empty || string.IsNullOrWhiteSpace(loaded.ReaderId))
            {
                return false;
            }

            scope = loaded with { ReaderId = loaded.ReaderId.Trim() };
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public string DirectoryFor(StaffQueueScope scope)
    {
        if (!OfflineEnvironmentKey.TryCreate(scope.BaseUrl, out var environment))
        {
            throw new InvalidOperationException("API BaseUrl không hợp lệ.");
        }

        return Path.Combine(
            Root,
            "staff",
            environment,
            scope.UserId.ToString("D"),
            scope.EventId.ToString("D"),
            scope.DistanceId.ToString("D"),
            scope.CheckpointId.ToString("D"),
            scope.ReaderId.Trim());
    }

    private StaffAppendResult FinishWrite(string directory, string key, string epc, StaffTimingLap lap)
    {
        var problem = WriteNew(directory, lap);
        if (problem is not null)
        {
            _unpersisted[key] = lap;
            return new StaffAppendResult(false, lap, problem);
        }

        _unpersisted.Remove(key);
        _held[directory][epc] = lap;
        return new StaffAppendResult(true, lap, null);
    }

    private void Load(string directory)
    {
        if (!_loaded.Add(directory))
        {
            LoadHolds(directory);
            return;
        }

        var map = new Dictionary<string, StaffTimingLap>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                var name = Path.GetFileName(path);
                if (string.Equals(name, HoldFileName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, GrantFileName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out _))
                {
                    CorruptFiles.Add(path);
                    continue;
                }

                StaffTimingLap? lap;
                try
                {
                    lap = JsonSerializer.Deserialize<StaffTimingLap>(File.ReadAllText(path), Json);
                }
                catch (JsonException)
                {
                    CorruptFiles.Add(path);
                    continue;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    NoteIo(ex);
                    CorruptFiles.Add(path + " (" + ex.Message + ")");
                    continue;
                }

                if (lap is null || lap.ReadId == Guid.Empty || string.IsNullOrWhiteSpace(lap.TagId) || !StaffLapStatus.IsHeld(lap.Status))
                {
                    CorruptFiles.Add(path);
                    continue;
                }

                if (!map.TryGetValue(lap.TagId, out var current) || lap.ObservedAtUtc < current.ObservedAtUtc)
                {
                    map[lap.TagId] = lap;
                }
            }
        }

        _held[directory] = map;
        LoadHolds(directory);
    }

    private void LoadHolds(string directory)
    {
        var path = Path.Combine(directory, HoldFileName);
        if (!File.Exists(path))
        {
            return;
        }

        if (HoldReadFault is Exception fault)
        {
            HoldReadFault = null;
            NoteIo(fault);
            _holdsUnreadable.Add(directory);
            return;
        }

        try
        {
            var ids = JsonSerializer.Deserialize<List<Guid>>(File.ReadAllText(path), Json);
            if (ids is null)
            {
                MarkHoldUnreadable(directory);
                return;
            }

            foreach (var id in ids)
            {
                _blockHolds.Add(id);
            }

            _holdsUnreadable.Remove(directory);
        }
        catch (JsonException)
        {
            CorruptFiles.Add(path);
            MarkHoldUnreadable(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoteIo(ex);
            _holdsUnreadable.Add(directory);
            CorruptFiles.Add(path + " (" + ex.Message + ")");
        }
    }

    private void MarkHoldUnreadable(string directory)
    {
        _holdsUnreadable.Add(directory);
        StorageProblem ??= "Không đọc được danh sách chặn.";
    }

    private bool WriteHolds(string directory)
    {
        if (HoldWriteFault is not null)
        {
            NoteIo(HoldWriteFault);
            return false;
        }

        if (_holdsUnreadable.Contains(directory))
        {
            return false;
        }

        var path = Path.Combine(directory, HoldFileName);
        var ids = _held.TryGetValue(directory, out var map)
            ? map.Values.Select(lap => lap.ReadId).Where(_blockHolds.Contains).ToArray()
            : [];
        try
        {
            if (ids.Length == 0)
            {
                if (_holdsUnreadable.Contains(directory))
                {
                    return false;
                }

                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return true;
            }

            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(ids, Json));
            File.Move(temp, path, overwrite: true);
            _holdsUnreadable.Remove(directory);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoteIo(ex);
            return false;
        }
    }

    private string? WriteNew(string directory, StaffTimingLap lap)
    {
        if (FailNextWrites > 0)
        {
            FailNextWrites--;
            return "Không ghi được lượt xuống đĩa.";
        }

        var finalPath = Path.Combine(directory, lap.ReadId.ToString("D") + ".json");
        var temp = finalPath + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(lap, Json));
            File.Move(temp, finalPath);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            return "Không ghi được lượt xuống đĩa. " + ex.Message;
        }
    }

    private bool TryReplace(string directory, StaffTimingLap lap)
    {
        if (FailNextWrites > 0)
        {
            FailNextWrites--;
            return false;
        }

        try
        {
            Replace(directory, lap);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Replace(string directory, StaffTimingLap lap)
    {
        var finalPath = Path.Combine(directory, lap.ReadId.ToString("D") + ".json");
        var temp = finalPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(lap, Json));
        File.Move(temp, finalPath, overwrite: true);
    }

    private void BlockUnpersisted(string directory)
    {
        var prefix = directory + "\n";
        foreach (var pair in _unpersisted.ToArray())
        {
            if (!pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            pair.Value.Status = StaffLapStatus.Blocked;
            _blockHolds.Add(pair.Value.ReadId);
        }
    }

    private bool TryCreateDirectory(string directory)
    {
        if (DirectoryFault is Exception fault)
        {
            DirectoryFault = null;
            NoteIo(fault);
            return false;
        }

        try
        {
            Directory.CreateDirectory(directory);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoteIo(ex);
            return false;
        }
    }

    private bool TryReadMarker(string path, out StaffQueueScope scope)
    {
        scope = new StaffQueueScope("", Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "");
        try
        {
            var loaded = JsonSerializer.Deserialize<StaffQueueScope>(File.ReadAllText(path), Json);
            if (loaded is null)
            {
                return false;
            }

            scope = loaded with { ReaderId = loaded.ReaderId.Trim() };
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoteIo(ex);
            return false;
        }
    }

    private static bool MarkerComplete(StaffQueueScope scope)
        => scope.UserId != Guid.Empty
           && scope.EventId != Guid.Empty
           && scope.DistanceId != Guid.Empty
           && scope.CheckpointId != Guid.Empty
           && !string.IsNullOrWhiteSpace(scope.ReaderId);

    private static bool SameMarker(StaffQueueScope left, StaffQueueScope right)
        => SameBase(left.BaseUrl, right.BaseUrl)
           && left.UserId == right.UserId
           && left.EventId == right.EventId
           && left.DistanceId == right.DistanceId
           && left.CheckpointId == right.CheckpointId
           && string.Equals(left.ReaderId, right.ReaderId, StringComparison.OrdinalIgnoreCase);

    private static bool SameBase(string left, string right)
        => string.Equals(left.Trim().TrimEnd('/'), right.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private void NoteIo(Exception ex) => StorageProblem = ex.Message;

    private string GrantPath() => Path.Combine(Root, GrantFileName);

    private static string UnpersistedKey(string directory, string epc) => directory + "\n" + epc;

    private static DateTime AsUtc(DateTime value)
        => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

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
