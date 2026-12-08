using System.Globalization;
using System.Text;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

public sealed record OfflineExportAuthority(Guid OrganizerId);

public sealed record OfflineExportChoice(Guid OrganizerId, Guid EventId, string Name);

public sealed record OfflineTimingCsvExport(bool Succeeded, int LapCount, string? FilePath, string Message);

/// <summary>
/// Đọc lượt timing đã lưu và ghi CSV. Không gửi API, không đổi file timing hay assignment.
/// </summary>
public static class OfflineTimingExport
{
    public const string EmptyMessage = "Chưa có lượt quét để xuất.";
    public const string OutsideSessionMessage = "Giải này không thuộc phiên đang mở. Không tạo file.";

    private static bool CanWrite(
        string? baseUrl,
        OfflineExportAuthority authority,
        Guid requestedOrganizerId,
        Guid eventId,
        OfflineBibStore bibs,
        OfflineTimingStore timing)
    {
        if (authority.OrganizerId == Guid.Empty
            || requestedOrganizerId == Guid.Empty
            || requestedOrganizerId != authority.OrganizerId
            || eventId == Guid.Empty)
        {
            return false;
        }

        return Choices(baseUrl, authority, bibs, timing)
            .Any(item => item.OrganizerId == authority.OrganizerId && item.EventId == eventId);
    }

    public static IReadOnlyList<OfflineExportChoice> Choices(
        string? baseUrl,
        OfflineExportAuthority authority,
        OfflineBibStore bibs,
        OfflineTimingStore timing)
    {
        if (authority.OrganizerId == Guid.Empty || !OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return [];
        }

        var organizerId = authority.OrganizerId;
        var names = new Dictionary<(Guid Organizer, Guid EventId), string>();
        foreach (var race in bibs.LoadCatalog(baseUrl).Events)
        {
            if (race.OrganizerId != organizerId)
            {
                continue;
            }

            names[(race.OrganizerId, race.EventId)] = string.IsNullOrWhiteSpace(race.Name)
                ? race.EventId.ToString("D")
                : race.Name.Trim();
        }

        var environment = Path.Combine(timing.Root, key);
        if (Directory.Exists(environment))
        {
            foreach (var organizerDirectory in Directory.EnumerateDirectories(environment))
            {
                if (!Guid.TryParse(Path.GetFileName(organizerDirectory), out var owner) || owner == Guid.Empty)
                {
                    continue;
                }

                if (owner != organizerId)
                {
                    continue;
                }

                foreach (var eventDirectory in Directory.EnumerateDirectories(organizerDirectory))
                {
                    if (!Guid.TryParse(Path.GetFileName(eventDirectory), out var eventId) || eventId == Guid.Empty)
                    {
                        continue;
                    }

                    if (!Directory.Exists(Path.Combine(eventDirectory, "timing")))
                    {
                        continue;
                    }

                    names.TryAdd((owner, eventId), eventId.ToString("D"));
                }
            }
        }

        return names
            .OrderBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Key.EventId)
            .Select(item => new OfflineExportChoice(item.Key.Organizer, item.Key.EventId, item.Value))
            .ToList();
    }

    public static OfflineTimingCsvExport Write(
        OfflineTimingStore timing,
        OfflineBibStore bibs,
        OfflineAssignmentStore assignments,
        string? baseUrl,
        OfflineExportAuthority authority,
        Guid requestedOrganizerId,
        Guid eventId,
        string? eventName,
        DateTime exportedAtUtc,
        Action<string, string>? write = null)
    {
        var title = string.IsNullOrWhiteSpace(eventName) ? eventId.ToString("D") : eventName.Trim();
        if (!CanWrite(baseUrl, authority, requestedOrganizerId, eventId, bibs, timing))
        {
            return new OfflineTimingCsvExport(false, 0, null, OutsideSessionMessage);
        }

        var organizerId = authority.OrganizerId;
        var laps = timing.List(baseUrl, organizerId, eventId)
            .Where(lap => lap.Status != OfflineTimingStatus.Suppressed)
            .ToList();
        if (laps.Count == 0)
        {
            return new OfflineTimingCsvExport(false, 0, null, EmptyMessage);
        }

        var maps = assignments.List(baseUrl, organizerId, eventId);
        var roster = Roster(bibs, baseUrl, organizerId, eventId);
        var csv = new StringBuilder();
        csv.Append('\uFEFF');
        csv.Append("eventId,checkpointId,readId,observedAtUtc,epc,registrationId,bibNumber,syncStatus,athleteName");
        csv.Append('\n');
        foreach (var lap in laps)
        {
            var registrationId = lap.RegistrationId is Guid id && id != Guid.Empty ? id : Guid.Empty;
            var map = maps.FirstOrDefault(item =>
                string.Equals(item.Epc, lap.Epc, StringComparison.OrdinalIgnoreCase));
            if (registrationId == Guid.Empty && map is not null)
            {
                registrationId = map.RegistrationId;
            }

            var bib = FirstText(lap.BibNumber, map?.BibNumber, registrationId == Guid.Empty ? null : roster.Bib(registrationId));
            var athlete = FirstText(map?.FullName, registrationId == Guid.Empty ? null : roster.Name(registrationId));
            csv.Append(Cell(eventId.ToString("D"))).Append(',');
            csv.Append(Cell(lap.CheckpointId.ToString("D"))).Append(',');
            csv.Append(Cell(lap.ReadId.ToString("D"))).Append(',');
            csv.Append(Cell(FormatUtc(lap.ObservedAtUtc))).Append(',');
            csv.Append(Cell(lap.Epc)).Append(',');
            csv.Append(Cell(registrationId == Guid.Empty ? "" : registrationId.ToString("D"))).Append(',');
            csv.Append(Cell(bib)).Append(',');
            csv.Append(Cell(lap.Status)).Append(',');
            csv.Append(Cell(athlete));
            csv.Append('\n');
        }

        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return new OfflineTimingCsvExport(false, 0, null, OutsideSessionMessage);
        }

        var directory = Path.Combine(timing.Root, key, organizerId.ToString("D"), eventId.ToString("D"), "exports");
        var stamp = FormatUtc(exportedAtUtc).Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        var fileName = $"scans-{eventId:D}-{stamp}.csv";
        var path = Path.Combine(directory, fileName);
        var suffix = 2;
        while (File.Exists(path))
        {
            fileName = $"scans-{eventId:D}-{stamp}-{suffix}.csv";
            path = Path.Combine(directory, fileName);
            suffix++;
        }

        if (!CanWrite(baseUrl, authority, requestedOrganizerId, eventId, bibs, timing))
        {
            return new OfflineTimingCsvExport(false, 0, null, OutsideSessionMessage);
        }

        try
        {
            (write ?? GatewayConfigStore.SaveAtomic)(path, csv.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new OfflineTimingCsvExport(
                false,
                0,
                null,
                $"Không xuất được CSV vào '{path}'. {ex.Message}");
        }

        return new OfflineTimingCsvExport(
            true,
            laps.Count,
            path,
            $"Đã xuất {laps.Count} lượt của {title}. File chỉ gồm dữ liệu đã lưu trên máy này. {path}");
    }

    private static string FormatUtc(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    }

    private static string? FirstText(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return "";
    }

    private static string Cell(string? value)
    {
        var text = value ?? "";
        if (text.Contains('"', StringComparison.Ordinal)
            || text.Contains(',', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal)
            || text.Contains('\r', StringComparison.Ordinal))
        {
            return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return text;
    }

    private static RosterIndex Roster(OfflineBibStore bibs, string? baseUrl, Guid organizerId, Guid eventId)
    {
        var bibsByRegistration = new Dictionary<Guid, string>();
        var names = new Dictionary<Guid, string>();
        foreach (var race in bibs.LoadCatalog(baseUrl).Events)
        {
            if (race.OrganizerId != organizerId || race.EventId != eventId)
            {
                continue;
            }

            foreach (var distance in race.Distances)
            {
                foreach (var row in distance.Registrations)
                {
                    if (row.RegistrationId == Guid.Empty)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(row.BibNumber))
                    {
                        bibsByRegistration[row.RegistrationId] = row.BibNumber.Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(row.FullName))
                    {
                        names[row.RegistrationId] = row.FullName.Trim();
                    }
                }
            }
        }

        return new RosterIndex(bibsByRegistration, names);
    }

    private sealed class RosterIndex(Dictionary<Guid, string> bibs, Dictionary<Guid, string> names)
    {
        public string? Bib(Guid registrationId) => bibs.TryGetValue(registrationId, out var bib) ? bib : null;

        public string? Name(Guid registrationId) => names.TryGetValue(registrationId, out var name) ? name : null;
    }
}
