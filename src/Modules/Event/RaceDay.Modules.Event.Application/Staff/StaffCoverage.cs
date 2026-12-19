using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;

namespace RaceDay.Modules.Event.Application.Staff;

/// <summary>Cự ly còn thiếu nhân sự: thiếu Race staff và/hoặc Photographer.</summary>
public sealed record StaffCoverageGap(Guid DistanceId, string DistanceName, bool MissingRaceStaff, bool MissingPhotographer);

/// <summary>
/// Điều kiện gửi duyệt: mỗi cự ly có ít nhất 1 Race staff và 1 Photographer được gán vào cự ly đó
/// (phân công chưa gỡ, <see cref="EventStaffMember.DistanceId"/> = cự ly).
/// </summary>
public static class StaffCoverage
{
    public const string ErrorCode = "STAFF_COVERAGE_MISSING";

    public static IReadOnlyList<StaffCoverageGap> MissingByDistance(
        IEnumerable<EventDistance> distances,
        IEnumerable<EventStaffMember> members)
    {
        var open = members.Where(m => m.Status != EventStaffStatus.Revoked).ToList();
        var gaps = new List<StaffCoverageGap>();
        foreach (var d in distances)
        {
            var raceStaff = open.Any(m => m.DistanceId == d.Id && m.Role == EventStaffRole.RaceStaff);
            var photographer = open.Any(m => m.DistanceId == d.Id && m.Role == EventStaffRole.Photographer);
            if (!raceStaff || !photographer)
            {
                gaps.Add(new StaffCoverageGap(d.Id, d.Name, !raceStaff, !photographer));
            }
        }

        return gaps;
    }

    public static string Message(IReadOnlyList<StaffCoverageGap> gaps)
    {
        var parts = gaps.Select(g =>
        {
            var need = (g.MissingRaceStaff, g.MissingPhotographer) switch
            {
                (true, true) => "1 Race staff và 1 Photographer",
                (true, false) => "1 Race staff",
                _ => "1 Photographer"
            };
            return $"{g.DistanceName}: cần {need}";
        });
        return "Mỗi cự ly cần ít nhất 1 Race staff và 1 Photographer trước khi gửi duyệt. " + string.Join("; ", parts) + ".";
    }
}
