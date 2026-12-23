using System.Text.Json;
using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Staff;

public enum EventStaffRole
{
    /// <summary>Gộp Coordinator + Volunteer (DB value 0). Legacy Volunteer=2 được migrate về 0.</summary>
    RaceStaff = 0,
    Photographer = 1
}

public enum EventStaffStatus
{
    Invited = 0,
    Active = 1,
    Revoked = 2
}

/// <summary>Điểm / nhiệm vụ gán cho nhân sự (id ổn định từ FE map:… / duty:…).</summary>
public sealed record StaffStationAssignment(string StationId, string? StationLabel);

/// <summary>
/// Phân công một hồ sơ nhân sự (<see cref="OrganizerStaff"/>) vào một giải. Tên, email, SĐT đọc từ hồ sơ.
/// Role và UserId chép từ hồ sơ để các truy vấn quyền theo (EventId, UserId) giữ nguyên.
/// </summary>
public sealed class EventStaffMember : AggregateRoot
{
    /// <summary>Photographer: 1 vị trí chính + tối đa 4 vị trí phụ (checkpoint cùng cự ly).</summary>
    public const int MaxPhotographerStations = 5;
    /// <summary>Race staff: đúng 1 vị trí.</summary>
    public const int MaxRaceStaffStations = 1;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public Guid EventId { get; private set; }
    public Guid OrganizerStaffId { get; private set; }
    public EventStaffRole Role { get; private set; }
    public EventStaffStatus Status { get; private set; } = EventStaffStatus.Invited;
    public Guid? UserId { get; private set; }

    /// <summary>Primary (điểm đầu) — giữ để tương thích query cũ / SQL clear distance.</summary>
    public string? StationId { get; private set; }
    public string? StationLabel { get; private set; }

    /// <summary>
    /// Cự ly nhân sự phụ trách. Mỗi phân công chỉ thuộc 1 cự ly; mọi checkpoint (chính và phụ) phải thuộc cự ly này.
    /// NULL = chưa gán cự ly (dữ liệu cũ hoặc chưa chọn).
    /// </summary>
    public Guid? DistanceId { get; private set; }

    /// <summary>jsonb: [{ "stationId", "stationLabel" }]. Phần tử đầu là vị trí chính, sau đó là vị trí phụ (Photographer).</summary>
    public string StationsJson { get; private set; } = "[]";

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private EventStaffMember()
    {
    }

    public IReadOnlyList<StaffStationAssignment> GetStations()
    {
        var list = DeserializeStations(StationsJson);
        if (list.Count > 0)
        {
            return list;
        }

        if (!string.IsNullOrWhiteSpace(StationId))
        {
            return [new StaffStationAssignment(StationId, StationLabel)];
        }

        return [];
    }

    /// <summary>
    /// Phân công hồ sơ vào giải. Hồ sơ đã đăng nhập (Active) thì phân công Active ngay,
    /// chưa đăng nhập thì Invited cho tới lần đăng nhập đầu.
    /// </summary>
    public static EventStaffMember Assign(
        Guid eventId,
        OrganizerStaff profile,
        IReadOnlyList<StaffStationAssignment>? stations = null,
        Guid? distanceId = null)
    {
        if (eventId == Guid.Empty)
        {
            throw new DomainException("Event không hợp lệ.");
        }

        ArgumentNullException.ThrowIfNull(profile);
        profile.EnsureNotRemoved();

        var now = DateTime.UtcNow;
        var member = new EventStaffMember
        {
            EventId = eventId,
            OrganizerStaffId = profile.Id,
            Role = profile.Role,
            UserId = profile.UserId,
            Status = profile.Status == OrganizerStaffStatus.Active
                ? EventStaffStatus.Active
                : EventStaffStatus.Invited,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        member.AssignStations(stations ?? [], distanceId);
        return member;
    }

    /// <summary>Gán 1 vị trí (race-staff) hoặc thay toàn bộ bằng 1 điểm.</summary>
    public void AssignStation(string? stationId, string? stationLabel)
    {
        AssignStations(BuildInitial(stationId, stationLabel));
    }

    /// <summary>
    /// Thay cự ly và vị trí. Phần tử đầu là vị trí chính (checkpoint hoặc nhiệm vụ), các phần tử sau là
    /// vị trí phụ của Photographer (chỉ checkpoint). Mọi checkpoint phải thuộc cùng một cự ly.
    /// <paramref name="distanceId"/> null: suy ra từ checkpoint, nếu chỉ có nhiệm vụ thì giữ cự ly hiện tại.
    /// </summary>
    public void AssignStations(IReadOnlyList<StaffStationAssignment>? stations, Guid? distanceId = null)
    {
        if (Status == EventStaffStatus.Revoked)
        {
            throw new DomainException("Không gán vị trí cho nhân sự đã gỡ.");
        }

        var normalized = NormalizeStationList(stations);
        if (Role != EventStaffRole.Photographer && normalized.Count > MaxRaceStaffStations)
        {
            throw new DomainException("Mỗi nhân sự chỉ được gán 1 vị trí trong một giải.");
        }

        if (normalized.Count > MaxPhotographerStations)
        {
            throw new DomainException(
                $"Photographer tối đa 1 vị trí chính và {MaxPhotographerStations - 1} vị trí phụ.");
        }

        if (normalized.Skip(1).Any(s => MapStationDistance(s.StationId) is null))
        {
            throw new DomainException("Vị trí phụ phải là checkpoint trong cự ly được gán.");
        }

        var mapDistances = normalized
            .Select(s => MapStationDistance(s.StationId))
            .Where(d => d is not null)
            .Select(d => d!.Value)
            .Distinct()
            .ToList();
        if (mapDistances.Count > 1)
        {
            throw new DomainException("Mỗi nhân sự chỉ được gán trong 1 cự ly.");
        }

        var resolved = distanceId is { } d0 && d0 != Guid.Empty
            ? d0
            : mapDistances.Count == 1 ? mapDistances[0] : DistanceId;
        if (mapDistances.Count == 1 && mapDistances[0] != resolved)
        {
            throw new DomainException("Checkpoint không thuộc cự ly được gán cho nhân sự.");
        }

        DistanceId = resolved;
        StationsJson = JsonSerializer.Serialize(normalized, JsonOpts);
        var primary = normalized.FirstOrDefault();
        StationId = primary?.StationId;
        StationLabel = primary?.StationLabel;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Gỡ mọi điểm map gắn cự ly đã xóa (map:{distanceId}:…).</summary>
    public bool RemoveStationsForDistance(Guid distanceId)
    {
        if (distanceId == Guid.Empty)
        {
            return false;
        }

        var prefix = $"map:{distanceId}:";
        var current = GetStations().ToList();
        var next = current
            .Where(s => !s.StationId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ownsDistance = DistanceId == distanceId;
        if (next.Count == current.Count && !ownsDistance)
        {
            return false;
        }

        if (ownsDistance)
        {
            // Cự ly bị xoá: bỏ cự ly và mọi vị trí (vị trí phụ không đứng một mình được).
            DistanceId = null;
            next = [];
        }

        StationsJson = JsonSerializer.Serialize(next, JsonOpts);
        StationId = next.FirstOrDefault()?.StationId;
        StationLabel = next.FirstOrDefault()?.StationLabel;
        UpdatedAtUtc = DateTime.UtcNow;
        return true;
    }

    public void Revoke()
    {
        if (Status == EventStaffStatus.Revoked)
        {
            return;
        }

        Status = EventStaffStatus.Revoked;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void LinkUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return;
        }

        UserId = userId;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Kích hoạt sau lần đăng nhập đầu (khác đăng ký public).</summary>
    public void Activate(Guid? userId = null)
    {
        if (Status == EventStaffStatus.Revoked)
        {
            throw new DomainException("Không kích hoạt nhân sự đã gỡ.");
        }

        if (userId is { } uid && uid != Guid.Empty)
        {
            UserId = uid;
        }

        Status = EventStaffStatus.Active;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    private static List<StaffStationAssignment> BuildInitial(string? stationId, string? stationLabel)
    {
        var id = NormalizeStationId(stationId);
        if (id is null)
        {
            return [];
        }

        return
        [
            new StaffStationAssignment(
                id,
                string.IsNullOrWhiteSpace(stationLabel) ? null : stationLabel.Trim())
        ];
    }

    private static List<StaffStationAssignment> NormalizeStationList(
        IReadOnlyList<StaffStationAssignment>? stations)
    {
        if (stations is null || stations.Count == 0)
        {
            return [];
        }

        var result = new List<StaffStationAssignment>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in stations)
        {
            var id = NormalizeStationId(s.StationId);
            if (id is null || !seen.Add(id))
            {
                continue;
            }

            result.Add(new StaffStationAssignment(
                id,
                string.IsNullOrWhiteSpace(s.StationLabel) ? null : s.StationLabel.Trim()));
        }

        return result;
    }

    private static List<StaffStationAssignment> DeserializeStations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "[]")
        {
            return [];
        }

        try
        {
            var items = JsonSerializer.Deserialize<List<StaffStationAssignmentDto>>(json, JsonOpts);
            if (items is null || items.Count == 0)
            {
                return [];
            }

            return NormalizeStationList(
                items
                    .Select(x => new StaffStationAssignment(x.StationId ?? "", x.StationLabel))
                    .ToList());
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Cự ly của checkpoint dạng <c>map:{distanceId}:{checkpointId}</c>; nhiệm vụ (duty:…) trả null.</summary>
    public static Guid? MapStationDistance(string? stationId)
    {
        if (string.IsNullOrWhiteSpace(stationId))
        {
            return null;
        }

        var parts = stationId.Trim().Split(':', 3);
        return parts.Length == 3 && parts[0] == "map" && Guid.TryParse(parts[1], out var id) ? id : null;
    }

    private static string? NormalizeStationId(string? stationId)
        => string.IsNullOrWhiteSpace(stationId) ? null : stationId.Trim();

    private sealed record StaffStationAssignmentDto(string? StationId, string? StationLabel);
}
