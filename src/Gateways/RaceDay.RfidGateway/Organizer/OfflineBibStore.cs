using System.Text.Json;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Roster BIB dưới offline\ cạnh EXE. File công bố là rosters/{distanceId}.json.
/// event.json chỉ trỏ tới roster đã ghi xong. File tạm và .bak nằm cùng thư mục.
/// </summary>
public sealed class OfflineBibStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly Action<string, string> _write;

    public OfflineBibStore(string? root = null, Action<string, string>? write = null)
    {
        Root = Path.GetFullPath(root ?? OfflineBibPaths.Root());
        _write = write ?? GatewayConfigStore.SaveAtomic;
    }

    public string Root { get; }

    public OfflineRosterSnapshot Commit(
        OfflineDownloadScope scope,
        IEnumerable<RegistrationItem>? registrations,
        DateTime downloadedAtUtc)
    {
        if (!OfflineEnvironmentKey.TryCreate(scope.BaseUrl, out var environmentKey))
        {
            throw new OfflineBibWriteException(Root, new IOException("API BaseUrl không hợp lệ."));
        }

        if (scope.OrganizerId == Guid.Empty || scope.EventId == Guid.Empty || scope.DistanceId == Guid.Empty)
        {
            throw new OfflineBibWriteException(Root, new IOException("Thiếu mã người tổ chức, giải hoặc cự ly."));
        }

        var when = ToUtc(downloadedAtUtc);
        var commitId = Guid.NewGuid();
        var eventName = CleanName(scope.EventName, scope.EventId);
        var eventDate = CleanDate(scope.EventDate);
        var distanceName = CleanName(scope.DistanceName, scope.DistanceId);
        var roster = new OfflineRosterFile
        {
            CommitId = commitId,
            EventId = scope.EventId,
            EventName = eventName,
            EventDate = eventDate,
            DistanceId = scope.DistanceId,
            DistanceName = distanceName,
            DownloadedAtUtc = when,
            Registrations = BibRosterRules.Select(registrations, scope.DistanceId).ToList()
        };

        var eventDirectory = EventDirectory(environmentKey, scope.OrganizerId, scope.EventId);
        var eventPath = Path.Combine(eventDirectory, "event.json");
        var distanceKey = scope.DistanceId.ToString("D");
        var rosterPath = Path.Combine(eventDirectory, "rosters", RosterFileName(scope.DistanceId));
        var index = ReadIndexForUpdate(eventPath, scope.EventId);
        var hadPrevious = index.Distances.ContainsKey(distanceKey);
        var target = rosterPath;
        try
        {
            PublishRoster(rosterPath, Serialize(roster));
            target = eventPath;
            index.EventId = scope.EventId;
            index.Name = eventName;
            index.Date = eventDate;
            index.Distances[distanceKey] = commitId.ToString("D");
            _write(eventPath, Serialize(index));
            TryDelete(rosterPath + ".bak");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            if (!hadPrevious)
            {
                TryDelete(rosterPath);
            }

            throw new OfflineBibWriteException(target, ex);
        }

        return ToSnapshot(scope.OrganizerId, roster);
    }

    public OfflineRosterOpen Open(string? baseUrl, Guid organizerId, Guid eventId, Guid distanceId)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var environmentKey))
        {
            return new OfflineRosterOpen(false, "URL đăng nhập không hợp lệ, nên không mở được thư mục môi trường.", null);
        }

        var eventDirectory = EventDirectory(environmentKey, organizerId, eventId);
        var eventPath = Path.Combine(eventDirectory, "event.json");
        if (!File.Exists(eventPath))
        {
            return new OfflineRosterOpen(false, "Chưa có bản BIB đã lưu cho giải này.", null);
        }

        OfflineEventIndexFile index;
        try
        {
            index = ReadIndex(eventPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new OfflineRosterOpen(false, $"Không đọc được event.json tại '{eventPath}'. {ex.Message}", null);
        }

        if (index.EventId != eventId
            || !index.Distances.TryGetValue(distanceId.ToString("D"), out var commitText)
            || !Guid.TryParse(commitText, out var commitId))
        {
            return new OfflineRosterOpen(false, "Chưa có bản BIB đã lưu cho cự ly này.", null);
        }

        var rosterPath = Path.Combine(eventDirectory, "rosters", RosterFileName(distanceId));
        if (!TryResolvePublished(rosterPath, eventId, distanceId, commitId, out var parsed, out var error))
        {
            return new OfflineRosterOpen(false, error ?? $"Không đọc được roster tại '{rosterPath}'.", null);
        }

        return new OfflineRosterOpen(true, "Dữ liệu trên máy này.", ToSnapshot(organizerId, parsed!));
    }

    public OfflineCatalogSnapshot LoadCatalog(string? baseUrl)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var environmentKey))
        {
            return Empty(null, Root, "URL đăng nhập không hợp lệ, nên chưa chọn được thư mục môi trường." + Environment.NewLine + Root);
        }

        var environmentDirectory = Path.Combine(Root, environmentKey);
        if (!Directory.Exists(environmentDirectory))
        {
            return Empty(
                environmentKey,
                environmentDirectory,
                "Chưa có danh sách BIB đã lưu cho URL này." + Environment.NewLine + environmentDirectory);
        }

        var unreadable = new List<string>();
        var found = new List<PendingEvent>();
        foreach (var organizerDirectory in EnumerateDirectories(environmentDirectory, unreadable))
        {
            if (!Guid.TryParse(Path.GetFileName(organizerDirectory), out var organizerId) || organizerId == Guid.Empty)
            {
                continue;
            }

            foreach (var eventDirectory in EnumerateDirectories(organizerDirectory, unreadable))
            {
                if (!Guid.TryParse(Path.GetFileName(eventDirectory), out var eventId) || eventId == Guid.Empty)
                {
                    continue;
                }

                var eventPath = Path.Combine(eventDirectory, "event.json");
                if (!File.Exists(eventPath))
                {
                    continue;
                }

                OfflineEventIndexFile index;
                try
                {
                    index = ReadIndex(eventPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    unreadable.Add(eventPath + ": " + ex.Message);
                    continue;
                }

                if (index.EventId != eventId)
                {
                    unreadable.Add(eventPath + ": eventId không khớp thư mục.");
                    continue;
                }

                var distances = new List<SavedDistanceEntry>();
                foreach (var pair in index.Distances)
                {
                    if (!Guid.TryParse(pair.Key, out var distanceId) || !Guid.TryParse(pair.Value, out var commitId))
                    {
                        unreadable.Add(eventPath + ": mục cự ly không hợp lệ.");
                        continue;
                    }

                    var rosterPath = Path.Combine(eventDirectory, "rosters", RosterFileName(distanceId));
                    if (!TryResolvePublished(rosterPath, eventId, distanceId, commitId, out var parsed, out var error))
                    {
                        unreadable.Add(error ?? rosterPath);
                        continue;
                    }

                    distances.Add(new SavedDistanceEntry(
                        distanceId,
                        parsed!.DistanceName,
                        AsUtc(parsed.DownloadedAtUtc),
                        parsed.Registrations));
                }

                if (distances.Count == 0)
                {
                    continue;
                }

                found.Add(new PendingEvent(
                    organizerId,
                    eventId,
                    string.IsNullOrWhiteSpace(index.Name) ? eventId.ToString("D") : index.Name.Trim(),
                    CleanDate(index.Date),
                    distances
                        .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(item => item.DistanceId)
                        .ToList()));
            }
        }

        var organizerCount = found.Select(item => item.OrganizerId).Distinct().Count();
        var events = found
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Date, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.EventId)
            .Select(item => new SavedEventEntry(
                item.OrganizerId,
                item.EventId,
                item.Name,
                item.Date,
                BuildEventLabel(item, found, organizerCount),
                LabelDistances(item.Distances)))
            .ToList();
        var message = events.Count == 0
            ? "Chưa có danh sách BIB đã lưu cho URL này." + Environment.NewLine + environmentDirectory
            : "Dữ liệu trên máy này. Thư mục: " + environmentDirectory;
        return new OfflineCatalogSnapshot(Root, environmentKey, environmentDirectory, message, events, unreadable);
    }

    public string? FindBibNumber(string? baseUrl, Guid organizerId, Guid eventId, Guid registrationId)
    {
        if (registrationId == Guid.Empty)
        {
            return null;
        }

        foreach (var race in LoadCatalog(baseUrl).Events)
        {
            if (race.OrganizerId != organizerId || race.EventId != eventId)
            {
                continue;
            }

            foreach (var distance in race.Distances)
            {
                var row = distance.Registrations.FirstOrDefault(item => item.RegistrationId == registrationId);
                if (!string.IsNullOrWhiteSpace(row?.BibNumber))
                {
                    return row.BibNumber;
                }
            }
        }

        return null;
    }

    public static string BuildEventLabel(
        string name,
        string? date,
        Guid eventId,
        bool needsEventId,
        bool needsOrganizer,
        Guid organizerId)
    {
        var parts = new List<string> { name };
        if (!string.IsNullOrWhiteSpace(date))
        {
            parts.Add(date.Trim());
        }

        if (needsEventId)
        {
            parts.Add(eventId.ToString("D")[..8]);
        }

        if (needsOrganizer)
        {
            parts.Add("BTC " + organizerId.ToString("D")[..8]);
        }

        return string.Join(" · ", parts);
    }

    private OfflineCatalogSnapshot Empty(string? environmentKey, string environmentDirectory, string message) =>
        new(Root, environmentKey, environmentDirectory, message, [], []);

    private string EventDirectory(string environmentKey, Guid organizerId, Guid eventId) =>
        Path.Combine(Root, environmentKey, organizerId.ToString("D"), eventId.ToString("D"));

    private static OfflineEventIndexFile ReadIndexForUpdate(string eventPath, Guid eventId)
    {
        if (!File.Exists(eventPath))
        {
            return new OfflineEventIndexFile();
        }

        try
        {
            var index = ReadIndex(eventPath);
            if (index.EventId != eventId)
            {
                throw new IOException("event.json đang thuộc giải khác và không bị ghi đè.");
            }

            return index;
        }
        catch (OfflineBibWriteException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new OfflineBibWriteException(eventPath, ex);
        }
    }

    private static OfflineEventIndexFile ReadIndex(string path)
    {
        var index = JsonSerializer.Deserialize<OfflineEventIndexFile>(File.ReadAllText(path), Json)
            ?? throw new JsonException("event.json rỗng.");
        if (index.EventId == Guid.Empty)
        {
            throw new JsonException("event.json thiếu eventId.");
        }

        index.Distances ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return index;
    }

    private static bool TryReadRoster(
        string path,
        Guid eventId,
        Guid distanceId,
        Guid commitId,
        out OfflineRosterFile? roster,
        out string? error)
    {
        roster = null;
        error = null;
        if (!File.Exists(path))
        {
            error = $"Roster đã trỏ nhưng chưa có file '{path}'.";
            return false;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<OfflineRosterFile>(File.ReadAllText(path), Json);
            if (!IsComplete(parsed, eventId, distanceId, commitId))
            {
                error = $"Roster chưa ghi xong hoặc không hợp lệ: '{path}'.";
                return false;
            }

            roster = parsed;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"Không đọc được roster tại '{path}'. {ex.Message}";
            return false;
        }
    }

    private static bool IsComplete(OfflineRosterFile? roster, Guid eventId, Guid distanceId, Guid commitId)
    {
        if (roster is null
            || roster.CommitId != commitId
            || roster.EventId != eventId
            || roster.DistanceId != distanceId
            || roster.DownloadedAtUtc == default
            || string.IsNullOrWhiteSpace(roster.EventName)
            || string.IsNullOrWhiteSpace(roster.DistanceName)
            || roster.Registrations is null)
        {
            return false;
        }

        foreach (var row in roster.Registrations)
        {
            if (row is null
                || row.RegistrationId == Guid.Empty
                || string.IsNullOrWhiteSpace(row.BibNumber)
                || string.IsNullOrWhiteSpace(row.Status))
            {
                return false;
            }
        }

        return true;
    }

    private static OfflineRosterSnapshot ToSnapshot(Guid organizerId, OfflineRosterFile roster) =>
        new(
            roster.CommitId,
            organizerId,
            roster.EventId,
            roster.EventName,
            CleanDate(roster.EventDate),
            roster.DistanceId,
            roster.DistanceName,
            AsUtc(roster.DownloadedAtUtc),
            roster.Registrations);

    private static string BuildEventLabel(PendingEvent item, IReadOnlyList<PendingEvent> all, int organizerCount)
    {
        var sameNameAndDate = all.Count(other =>
            other.OrganizerId == item.OrganizerId
            && string.Equals(other.Name, item.Name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(other.Date ?? "", item.Date ?? "", StringComparison.OrdinalIgnoreCase));
        var sameName = all.Count(other =>
            other.OrganizerId == item.OrganizerId
            && string.Equals(other.Name, item.Name, StringComparison.OrdinalIgnoreCase));
        var needsEventId = sameNameAndDate > 1 || (string.IsNullOrWhiteSpace(item.Date) && sameName > 1);
        return BuildEventLabel(item.Name, item.Date, item.EventId, needsEventId, organizerCount > 1, item.OrganizerId);
    }

    private static IReadOnlyList<SavedDistanceEntry> LabelDistances(IReadOnlyList<SavedDistanceEntry> distances) =>
        distances
            .Select(item =>
            {
                var collide = distances.Count(other =>
                    string.Equals(other.Name, item.Name, StringComparison.OrdinalIgnoreCase)) > 1;
                return collide
                    ? item with { Name = item.Name + " · " + item.DistanceId.ToString("D")[..8] }
                    : item;
            })
            .ToList();

    private static IEnumerable<string> EnumerateDirectories(string path, List<string> unreadable)
    {
        try
        {
            return Directory.EnumerateDirectories(path).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unreadable.Add(path + ": " + ex.Message);
            return [];
        }
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json) + Environment.NewLine;

    private void PublishRoster(string finalPath, string contents)
    {
        var directory = Path.GetDirectoryName(finalPath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new IOException($"Đường dẫn roster không hợp lệ: {finalPath}");
        }

        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, "." + Path.GetFileName(finalPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            _write(temp, contents);
            if (File.Exists(finalPath))
            {
                File.Replace(temp, finalPath, finalPath + ".bak", ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, finalPath);
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static bool TryResolvePublished(
        string rosterPath,
        Guid eventId,
        Guid distanceId,
        Guid commitId,
        out OfflineRosterFile? roster,
        out string? error)
    {
        if (TryReadRoster(rosterPath, eventId, distanceId, commitId, out roster, out _))
        {
            TryDelete(rosterPath + ".bak");
            error = null;
            return true;
        }

        if (TryReadRoster(rosterPath + ".bak", eventId, distanceId, commitId, out roster, out error))
        {
            return true;
        }

        error ??= $"Roster chưa ghi xong hoặc không hợp lệ: '{rosterPath}'.";
        return false;
    }

    private static string RosterFileName(Guid distanceId) => distanceId.ToString("D") + ".json";

    private static string CleanName(string? name, Guid id) =>
        string.IsNullOrWhiteSpace(name) ? id.ToString("D") : name.Trim();

    private static string? CleanDate(string? date) =>
        string.IsNullOrWhiteSpace(date) ? null : date.Trim();

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime()
        : value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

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

    private sealed class OfflineRosterFile
    {
        public Guid CommitId { get; set; }
        public Guid EventId { get; set; }
        public string EventName { get; set; } = "";
        public string? EventDate { get; set; }
        public Guid DistanceId { get; set; }
        public string DistanceName { get; set; } = "";
        public DateTime DownloadedAtUtc { get; set; }
        public List<OfflineBibRegistration> Registrations { get; set; } = [];
    }

    private sealed class OfflineEventIndexFile
    {
        public Guid EventId { get; set; }
        public string Name { get; set; } = "";
        public string? Date { get; set; }
        public Dictionary<string, string> Distances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record PendingEvent(
        Guid OrganizerId,
        Guid EventId,
        string Name,
        string? Date,
        IReadOnlyList<SavedDistanceEntry> Distances);
}
