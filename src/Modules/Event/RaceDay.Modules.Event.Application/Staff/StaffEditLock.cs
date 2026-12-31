using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Staff;

/// <summary>Trạng thái khoá thay đổi nhân sự của một giải.</summary>
public sealed record EventStaffLockDto(bool Locked, DateTime StartsAtUtc, string? Reason);

/// <summary>
/// Khoá thay đổi nhân sự khi giải đã bắt đầu: từ giờ xuất phát sớm nhất (giờ Việt Nam) của ngày thi đấu,
/// hoặc giải đã Completed. Khi khoá, không phân công thêm, không đổi vị trí, không gỡ khỏi giải,
/// không sửa thông tin / xoá khỏi Organizer nhân sự đang làm việc ở giải đang diễn ra.
/// </summary>
public static class StaffEditLock
{
    public const string ErrorCode = "STAFF_EVENT_STARTED";

    public const string EventStartedMessage =
        "Giải đã bắt đầu nên không thể thêm, đổi vị trí hoặc gỡ nhân sự / nhiếp ảnh gia.";

    public const string OnDutyMessage =
        "Nhân sự đang làm việc ở giải đã bắt đầu ({0}) nên không thể sửa thông tin hoặc xoá khỏi danh sách.";

    /// <summary>Giờ bắt đầu giải (UTC): ngày thi đấu + giờ xuất phát; chưa có giờ thì 00:00 giờ Việt Nam.</summary>
    public static DateTime StartsAtUtc(DateOnly eventDate, TimeOnly? startTime)
        => RaceLocalTime.ToUtc(eventDate, startTime ?? TimeOnly.MinValue);

    public static bool HasStarted(RaceEventStatus status, DateOnly eventDate, TimeOnly? startTime, DateTime utcNow)
        => status == RaceEventStatus.Completed || utcNow >= StartsAtUtc(eventDate, startTime);

    /// <summary>Cần <see cref="RaceEvent.Distances"/> đã nạp để lấy giờ xuất phát sớm nhất.</summary>
    public static EventStaffLockDto For(RaceEvent race, DateTime utcNow)
    {
        var start = race.EarliestStart;
        var date = start is { } local ? DateOnly.FromDateTime(local) : race.EventDate;
        TimeOnly? time = start is { } clock ? TimeOnly.FromDateTime(clock) : null;
        var locked = HasStarted(race.Status, date, time, utcNow);
        return new EventStaffLockDto(locked, StartsAtUtc(date, time), locked ? EventStartedMessage : null);
    }

    /// <summary>Nạp thêm cự ly của <paramref name="race"/> (để có giờ xuất phát sớm nhất) rồi tính trạng thái khoá.</summary>
    public static async Task<EventStaffLockDto> ForAsync(
        IRaceEventRepository events,
        RaceEvent race,
        DateTime utcNow,
        CancellationToken ct)
    {
        var detailed = await events.GetByIdWithDetailsAsync(race.Id, ct) ?? race;
        return For(detailed, utcNow);
    }

    public static async Task EnsureNotStartedAsync(
        IRaceEventRepository events,
        RaceEvent race,
        DateTime utcNow,
        CancellationToken ct)
    {
        if ((await ForAsync(events, race, utcNow, ct)).Locked)
        {
            throw new DomainException(EventStartedMessage, ErrorCode);
        }
    }

    /// <summary>
    /// Phân công đang mở ở giải đã bắt đầu và chưa kết thúc (không tính giải đã huỷ).
    /// </summary>
    public static bool IsOnDuty(StaffAssignmentWithEvent assignment, DateTime utcNow)
        => assignment.Member.Status != EventStaffStatus.Revoked
           && assignment.EventStatus != RaceEventStatus.Cancelled
           && assignment.EventStatus != RaceEventStatus.Completed
           && HasStarted(assignment.EventStatus, assignment.EventDate, assignment.StartTime, utcNow)
           && StaffSchedule.NotEnded(assignment.EventDate, assignment.EndDate, RaceLocalTime.Today(utcNow));

    public static void EnsureNotOnDuty(IEnumerable<StaffAssignmentWithEvent> assignments, DateTime utcNow)
    {
        var onDuty = assignments.FirstOrDefault(a => IsOnDuty(a, utcNow));
        if (onDuty is not null)
        {
            throw new DomainException(string.Format(OnDutyMessage, onDuty.EventName), ErrorCode);
        }
    }
}
