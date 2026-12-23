using System.Text.Json;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Reports;

public enum EventReportCategory
{
    /// <summary>An toàn, y tế không bảo đảm.</summary>
    Safety = 0,
    /// <summary>Lừa đảo, thu tiền sai.</summary>
    Fraud = 1,
    /// <summary>Thông tin giải sai sự thật.</summary>
    Misinformation = 2,
    /// <summary>Tổ chức không đúng cam kết.</summary>
    Organization = 3,
    Other = 4
}

public enum EventReportStatus
{
    Open = 0,
    Resolved = 1,
    Dismissed = 2
}

/// <summary>
/// Báo cáo vi phạm về một giải, do VĐV đã đăng ký giải gửi. Chỉ Manager xem và xử lý; BTC không thấy
/// (khác khiếu nại <c>EventComplaint</c> gửi BTC). Tên/email người gửi là snapshot từ lượt đăng ký.
/// </summary>
public sealed class EventReport : AggregateRoot
{
    public const int MaxTitleLength = 200;
    public const int MaxContentLength = 2000;
    public const int MaxNoteLength = 1000;
    public const int MaxEvidenceLinks = 5;
    /// <summary>Số báo cáo chưa xử lý tối đa của một người cho một giải.</summary>
    public const int MaxOpenPerUserAndEvent = 3;

    public Guid EventId { get; private set; }
    public Guid ReporterUserId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public string ReporterName { get; private set; } = string.Empty;
    public string ReporterEmail { get; private set; } = string.Empty;
    public EventReportCategory Category { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public string EvidenceLinksJson { get; private set; } = "[]";
    public EventReportStatus Status { get; private set; } = EventReportStatus.Open;
    public string? ManagerNote { get; private set; }
    public Guid? HandledByUserId { get; private set; }
    public DateTime? HandledAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private EventReport() { }

    public static EventReport Create(
        Guid eventId,
        Guid reporterUserId,
        Guid registrationId,
        string reporterName,
        string reporterEmail,
        EventReportCategory category,
        string title,
        string content,
        IEnumerable<string>? evidenceLinks,
        DateTime nowUtc)
    {
        if (eventId == Guid.Empty || reporterUserId == Guid.Empty || registrationId == Guid.Empty)
            throw new DomainException("Thông tin báo cáo không hợp lệ.");
        if (!Enum.IsDefined(category))
            throw new DomainException("Loại báo cáo không hợp lệ.");

        var t = (title ?? string.Empty).Trim();
        var c = (content ?? string.Empty).Trim();
        if (t.Length is 0 or > MaxTitleLength)
            throw new DomainException($"Tiêu đề phải có từ 1 đến {MaxTitleLength} ký tự.");
        if (c.Length is 0 or > MaxContentLength)
            throw new DomainException($"Nội dung phải có từ 1 đến {MaxContentLength} ký tự.");

        var links = (evidenceLinks ?? [])
            .Select(l => (l ?? string.Empty).Trim())
            .Where(l => l.Length > 0)
            .Distinct()
            .ToList();
        if (links.Count > MaxEvidenceLinks)
            throw new DomainException($"Tối đa {MaxEvidenceLinks} liên kết minh chứng.");
        if (links.Any(l => !Uri.TryCreate(l, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps)))
            throw new DomainException("Liên kết minh chứng phải là URL http(s).");

        return new EventReport
        {
            EventId = eventId,
            ReporterUserId = reporterUserId,
            RegistrationId = registrationId,
            ReporterName = (reporterName ?? string.Empty).Trim(),
            ReporterEmail = (reporterEmail ?? string.Empty).Trim(),
            Category = category,
            Title = t,
            Content = c,
            EvidenceLinksJson = JsonSerializer.Serialize(links),
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Manager đóng báo cáo: Resolved (đã xử lý) hoặc Dismissed (không vi phạm). Bắt buộc ghi chú.</summary>
    public void Handle(EventReportStatus decision, Guid managerUserId, string note, DateTime nowUtc)
    {
        if (Status != EventReportStatus.Open)
            throw new DomainException("Báo cáo đã được xử lý.");
        if (decision == EventReportStatus.Open)
            throw new DomainException("Quyết định không hợp lệ.");
        var n = (note ?? string.Empty).Trim();
        if (n.Length is 0 or > MaxNoteLength)
            throw new DomainException($"Ghi chú xử lý phải có từ 1 đến {MaxNoteLength} ký tự.");

        Status = decision;
        ManagerNote = n;
        HandledByUserId = managerUserId;
        HandledAtUtc = nowUtc;
    }

    public void LinkPrizeDispute(PrizeDisputeLink link) =>
        EvidenceLinksJson = JsonSerializer.Serialize(link);

    public IReadOnlyList<string> GetEvidenceLinks() => PrizeDisputeLink.OrdinaryLinks(EvidenceLinksJson);
}
