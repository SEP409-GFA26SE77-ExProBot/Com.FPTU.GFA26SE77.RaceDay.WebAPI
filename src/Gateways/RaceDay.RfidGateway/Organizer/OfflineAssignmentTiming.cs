using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public static class OfflineAssignmentTiming
{
    public static void Annotate(OfflineTimingStore timing, OfflineAssignmentStore assignments, OfflineTimingScope scope, DateTime utcNow)
    {
        var maps = assignments.List(scope.BaseUrl, scope.OrganizerId, scope.EventId);
        foreach (var lap in timing.List(scope.BaseUrl, scope.OrganizerId, scope.EventId))
        {
            if (lap.Status == OfflineTimingStatus.ServerConfirmed)
            {
                continue;
            }

            var map = maps.FirstOrDefault(item =>
                string.Equals(item.Epc, lap.Epc, StringComparison.OrdinalIgnoreCase));
            if (map is null)
            {
                continue;
            }

            if (map.Status == OfflineAssignmentStatus.Conflict)
            {
                timing.NoteMap(
                    scope,
                    lap.ReadId,
                    map.BibNumber,
                    "conflict",
                    OfflineTimingStatus.Blocked,
                    map.ConflictReason ?? "Ánh xạ EPC đang xung đột.",
                    null);
                continue;
            }

            if (map.Status == OfflineAssignmentStatus.ServerConfirmed)
            {
                timing.NoteMap(
                    scope,
                    lap.ReadId,
                    map.BibNumber,
                    "server",
                    lap.Status == OfflineTimingStatus.WaitingForMap ? OfflineTimingStatus.Pending : lap.Status,
                    null,
                    null);
                continue;
            }

            timing.NoteMap(
                scope,
                lap.ReadId,
                map.BibNumber,
                "local",
                OfflineTimingStatus.WaitingForMap,
                "Ánh xạ mới lưu trên máy. Chờ server xác nhận đúng cặp EPC trước khi gửi lượt.",
                utcNow.AddDays(1));
        }
    }
}
