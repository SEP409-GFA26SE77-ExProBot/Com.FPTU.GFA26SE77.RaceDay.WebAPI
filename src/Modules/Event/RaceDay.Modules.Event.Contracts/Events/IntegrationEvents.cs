using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Contracts.Events;

public sealed record RaceEventCreatedIntegrationEvent(Guid RaceEventId, string Name, Guid OrganizerUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RaceEventSubmittedIntegrationEvent(Guid RaceEventId, string Name, Guid OrganizerUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RaceEventApprovedIntegrationEvent(Guid RaceEventId, string Name, Guid OrganizerUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RaceEventRejectedIntegrationEvent(Guid RaceEventId, string Name, Guid OrganizerUserId, string Reason) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>Manager đình chỉ giải; Reason và người thực hiện được ghi vào audit log.</summary>
public sealed record RaceEventSuspendedIntegrationEvent(
    Guid RaceEventId, string Name, Guid OrganizerUserId, string Reason, Guid SuspendedByUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>BTC gửi đơn kháng cáo đình chỉ.</summary>
public sealed record RaceEventSuspensionAppealedIntegrationEvent(
    Guid RaceEventId, string Name, Guid AppealId, Guid OrganizerUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>Manager chấp nhận (gỡ đình chỉ) hoặc từ chối đơn kháng cáo.</summary>
public sealed record RaceEventSuspensionAppealDecidedIntegrationEvent(
    Guid RaceEventId, string Name, Guid OrganizerUserId, Guid AppealId, bool Approved, string? Note, Guid DecidedByUserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>VĐV gửi báo cáo vi phạm về giải (chỉ Manager xem).</summary>
public sealed record EventReportSubmittedIntegrationEvent(
    Guid ReportId, Guid RaceEventId, string Name, Guid ReporterUserId, string Category) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>Manager đóng báo cáo vi phạm (resolved / dismissed).</summary>
public sealed record EventReportHandledIntegrationEvent(
    Guid ReportId, Guid RaceEventId, Guid ManagerUserId, string Decision, string? Note) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>BIB/kit đã phát (lần đầu). Không mang số CCCD đầy đủ của người nhận hộ, chỉ 4 số cuối.</summary>
public sealed record KitCollectedIntegrationEvent(
    Guid RegistrationId,
    Guid RaceEventId,
    string BibNumber,
    Guid StaffUserId,
    DateTime CollectedAtUtc,
    string? ProxyName,
    string? ProxyIdNumberLast4,
    bool OutsideWindow,
    string? OutsideWindowReason) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RegistrationCreatedIntegrationEvent(Guid RegistrationId, Guid RaceEventId, Guid UserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RegistrationConfirmedIntegrationEvent(
    Guid RegistrationId,
    Guid RaceEventId,
    Guid UserId,
    string BibNumber,
    string TicketCode) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

public sealed record RegistrationRejectedIntegrationEvent(
    Guid RegistrationId,
    Guid RaceEventId,
    Guid UserId,
    string Reason) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>Thanh toán muộn sau khi hết giữ chỗ và cự ly còn slot — đã khôi phục đơn.</summary>
public sealed record LatePaymentRestoredIntegrationEvent(
    Guid PaymentId,
    Guid RegistrationId,
    Guid RaceEventId,
    Guid UserId) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>Thanh toán muộn sau khi hết giữ chỗ nhưng hết slot / đóng ĐK — tạo refund chờ Manager duyệt.</summary>
public sealed record LatePaymentRefundRequiredIntegrationEvent(
    Guid PaymentId,
    Guid RegistrationId,
    Guid RaceEventId,
    Guid UserId,
    decimal Amount,
    string Currency,
    string Reason) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}

/// <summary>
/// BTC huỷ giải (2026-12-14). Finance tạo yêu cầu hoàn 100% tiền vé cho từng đăng ký đã thanh toán
/// (<see cref="PaidRegistrationIds"/>), chờ VĐV nhập STK và Manager duyệt + chuyển khoản (VietQR). Phí gói giải không hoàn.
/// </summary>
public sealed record RaceEventCancelledIntegrationEvent(
    Guid RaceEventId,
    string Name,
    Guid OrganizerUserId,
    string Reason,
    IReadOnlyList<Guid> PaidRegistrationIds) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}
