using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public static class StaffReaderScope
{
    public static ActiveRaceStaffCheckpoint RequireSingle(
        IReadOnlyList<ActiveRaceStaffCheckpoint> grants,
        Guid eventId)
    {
        var matches = grants.Where(grant => grant.EventId == eventId).ToList();
        if (matches.Count != 1)
        {
            throw new StaffRfidForbiddenException("Không có đúng một phân công checkpoint cho giải này.");
        }

        return matches[0];
    }

    public static IReadOnlyList<RfidReader> PairedAt(
        ActiveRaceStaffCheckpoint grant,
        IReadOnlyList<RfidReader> readers)
        => readers
            .Where(reader => reader.Status == RfidReaderStatus.Paired && SamePlace(grant, reader))
            .OrderBy(reader => reader.ReaderId, StringComparer.Ordinal)
            .ToArray();

    public static RfidReader RequirePaired(ActiveRaceStaffCheckpoint grant, RfidReader? reader)
    {
        if (reader is null || reader.Status != RfidReaderStatus.Paired || !SamePlace(grant, reader))
        {
            throw new StaffRfidForbiddenException("Đầu đọc không thuộc trạm được phân công.");
        }

        return reader;
    }

    public static bool SameSession(ActiveRaceStaffCheckpoint grant, StaffSessionLease lease)
        => grant.MemberId == lease.MemberId
           && grant.EventId == lease.EventId
           && grant.DistanceId == lease.DistanceId
           && grant.CheckpointId == lease.CheckpointId
           && string.Equals(grant.StationId, lease.StationId, StringComparison.Ordinal);

    private static bool SamePlace(ActiveRaceStaffCheckpoint grant, RfidReader reader)
        => reader.EventId == grant.EventId
           && reader.DistanceId == grant.DistanceId
           && reader.CheckpointId == grant.CheckpointId;
}
