using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.Domain.Staff;

/// <summary>
/// Lịch của nhân sự: một nhân sự không nhận hai giải có khoảng ngày [EventDate, EndDate ?? EventDate]
/// giao nhau (tính cả hai đầu). Giải đã huỷ không tính; giải bị từ chối vẫn tính.
/// </summary>
public static class StaffSchedule
{
    public static DateOnly LastDay(DateOnly eventDate, DateOnly? endDate)
        => endDate is { } end && end > eventDate ? end : eventDate;

    public static bool Overlaps(DateOnly aStart, DateOnly? aEnd, DateOnly bStart, DateOnly? bEnd)
        => aStart <= LastDay(bStart, bEnd) && bStart <= LastDay(aStart, aEnd);

    public static bool BlocksSchedule(RaceEventStatus status) => status != RaceEventStatus.Cancelled;

    /// <summary>Giải chưa kết thúc: ngày cuối ≥ hôm nay (giờ Việt Nam).</summary>
    public static bool NotEnded(DateOnly eventDate, DateOnly? endDate, DateOnly todayVietnam)
        => LastDay(eventDate, endDate) >= todayVietnam;
}
