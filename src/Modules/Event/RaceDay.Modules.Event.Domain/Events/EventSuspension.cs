using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Events;

public enum EventSuspensionStatus
{
    Active = 0,
    Lifted = 1
}

public enum SuspensionAppealStatus
{
    Pending = 0,
    Approved = 1,
    Declined = 2
}

/// <summary>
/// Một lần Manager đình chỉ giải. Gỡ đình chỉ chỉ qua việc Manager chấp nhận một đơn kháng cáo
/// (<see cref="ApproveAppeal"/>); bị từ chối thì BTC được gửi đơn mới. Không lưu cho lần khoá tự động do hết hạn gói.
/// </summary>
public sealed class EventSuspension : AggregateRoot
{
    public const int MaxReasonLength = 1000;
    public const int MaxNoteLength = 1000;

    private readonly List<EventSuspensionAppeal> _appeals = [];

    public Guid EventId { get; private set; }
    public RaceEventStatus PreviousStatus { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid SuspendedByUserId { get; private set; }
    public DateTime SuspendedAtUtc { get; private set; }
    public EventSuspensionStatus Status { get; private set; } = EventSuspensionStatus.Active;
    public DateTime? LiftedAtUtc { get; private set; }
    public Guid? LiftedByUserId { get; private set; }

    public IReadOnlyList<EventSuspensionAppeal> Appeals => _appeals;

    private EventSuspension() { }

    public static EventSuspension Create(
        Guid eventId, RaceEventStatus previousStatus, string reason, Guid suspendedByUserId, DateTime nowUtc)
    {
        var text = (reason ?? string.Empty).Trim();
        if (text.Length is 0 or > MaxReasonLength)
            throw new DomainException($"Lý do đình chỉ phải có từ 1 đến {MaxReasonLength} ký tự.");

        return new EventSuspension
        {
            EventId = eventId,
            PreviousStatus = previousStatus,
            Reason = text,
            SuspendedByUserId = suspendedByUserId,
            SuspendedAtUtc = nowUtc
        };
    }

    public EventSuspensionAppeal? PendingAppeal => _appeals.FirstOrDefault(a => a.Status == SuspensionAppealStatus.Pending);

    public EventSuspensionAppeal SubmitAppeal(Guid organizerUserId, string message, IEnumerable<string>? evidenceLinks, DateTime nowUtc)
    {
        if (Status != EventSuspensionStatus.Active)
            throw new DomainException("Giải không còn bị đình chỉ.");
        if (PendingAppeal is not null)
            throw new DomainException("Đã có đơn kháng cáo đang chờ Manager xử lý.");

        var appeal = EventSuspensionAppeal.Create(Id, EventId, organizerUserId, message, evidenceLinks, nowUtc);
        _appeals.Add(appeal);
        return appeal;
    }

    /// <summary>Chấp nhận đơn kháng cáo và gỡ đình chỉ. Trả về trạng thái giải cần khôi phục.</summary>
    public RaceEventStatus ApproveAppeal(Guid appealId, Guid managerUserId, string? note, DateTime nowUtc)
    {
        var appeal = GetPendingAppeal(appealId);
        appeal.Decide(SuspensionAppealStatus.Approved, managerUserId, note, nowUtc);
        Status = EventSuspensionStatus.Lifted;
        LiftedAtUtc = nowUtc;
        LiftedByUserId = managerUserId;
        return PreviousStatus;
    }

    public void DeclineAppeal(Guid appealId, Guid managerUserId, string note, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(note))
            throw new DomainException("Cần nhập lý do từ chối kháng cáo.");
        GetPendingAppeal(appealId).Decide(SuspensionAppealStatus.Declined, managerUserId, note, nowUtc);
    }

    private EventSuspensionAppeal GetPendingAppeal(Guid appealId)
    {
        if (Status != EventSuspensionStatus.Active)
            throw new DomainException("Giải không còn bị đình chỉ.");
        var appeal = _appeals.FirstOrDefault(a => a.Id == appealId)
            ?? throw new DomainException("Không tìm thấy đơn kháng cáo.");
        if (appeal.Status != SuspensionAppealStatus.Pending)
            throw new DomainException("Đơn kháng cáo đã được xử lý.");
        return appeal;
    }
}

public sealed class EventSuspensionAppeal : Entity
{
    public const int MaxMessageLength = 2000;
    public const int MaxEvidenceLinks = 5;

    public Guid SuspensionId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid OrganizerUserId { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public string EvidenceLinksJson { get; private set; } = "[]";
    public DateTime SubmittedAtUtc { get; private set; }
    public SuspensionAppealStatus Status { get; private set; } = SuspensionAppealStatus.Pending;
    public Guid? DecidedByUserId { get; private set; }
    public DateTime? DecidedAtUtc { get; private set; }
    public string? DecisionNote { get; private set; }

    private EventSuspensionAppeal() { }

    internal static EventSuspensionAppeal Create(
        Guid suspensionId, Guid eventId, Guid organizerUserId, string message, IEnumerable<string>? evidenceLinks, DateTime nowUtc)
    {
        var text = (message ?? string.Empty).Trim();
        if (text.Length is 0 or > MaxMessageLength)
            throw new DomainException($"Nội dung kháng cáo phải có từ 1 đến {MaxMessageLength} ký tự.");

        var links = (evidenceLinks ?? [])
            .Select(l => (l ?? string.Empty).Trim())
            .Where(l => l.Length > 0)
            .Distinct()
            .ToList();
        if (links.Count > MaxEvidenceLinks)
            throw new DomainException($"Tối đa {MaxEvidenceLinks} liên kết minh chứng.");
        if (links.Any(l => !Uri.TryCreate(l, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps)))
            throw new DomainException("Liên kết minh chứng phải là URL http(s).");

        return new EventSuspensionAppeal
        {
            SuspensionId = suspensionId,
            EventId = eventId,
            OrganizerUserId = organizerUserId,
            Message = text,
            EvidenceLinksJson = System.Text.Json.JsonSerializer.Serialize(links),
            SubmittedAtUtc = nowUtc
        };
    }

    internal void Decide(SuspensionAppealStatus decision, Guid managerUserId, string? note, DateTime nowUtc)
    {
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > EventSuspension.MaxNoteLength })
            throw new DomainException($"Ghi chú tối đa {EventSuspension.MaxNoteLength} ký tự.");
        Status = decision;
        DecidedByUserId = managerUserId;
        DecidedAtUtc = nowUtc;
        DecisionNote = text;
    }

    public IReadOnlyList<string> GetEvidenceLinks()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<List<string>>(EvidenceLinksJson) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
