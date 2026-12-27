using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Reports;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Reports;

public sealed record EventReportDto(
    Guid Id,
    Guid EventId,
    string EventName,
    string Category,
    string Title,
    string Content,
    IReadOnlyList<string> EvidenceLinks,
    string Status,
    string? ManagerNote,
    DateTime CreatedAtUtc,
    DateTime? HandledAtUtc,
    string? ReporterName = null,
    string? ReporterEmail = null) : RaceDay.Modules.Event.Application.Prizes.IPrizeCaseDto
{
    public string[] PaymentEvidenceLinks { get; set; } = [];
    public string[] DisputeEvidenceLinks { get; set; } = [];
}

public sealed record MyEventReportsDto(bool CanReport, string? CannotReportReason, IReadOnlyList<EventReportDto> Items);

public sealed record ManagerEventReportPageDto(
    IReadOnlyList<EventReportDto> Items, int Total, int OpenCount, int Page, int PageSize);

public static class EventReportCategories
{
    public static string ToApi(EventReportCategory c) => c switch
    {
        EventReportCategory.Safety => "safety",
        EventReportCategory.Fraud => "fraud",
        EventReportCategory.Misinformation => "misinformation",
        EventReportCategory.Organization => "organization",
        _ => "other"
    };

    public static EventReportCategory Parse(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "safety" => EventReportCategory.Safety,
        "fraud" => EventReportCategory.Fraud,
        "misinformation" => EventReportCategory.Misinformation,
        "organization" => EventReportCategory.Organization,
        "other" => EventReportCategory.Other,
        _ => throw new DomainException("Loại báo cáo không hợp lệ.")
    };

    public static string StatusToApi(EventReportStatus s) => s switch
    {
        EventReportStatus.Resolved => "resolved",
        EventReportStatus.Dismissed => "dismissed",
        _ => "open"
    };

    internal static EventReportDto ToDto(EventReport r, string eventName, bool forManager) => new(
        r.Id, r.EventId, eventName, ToApi(r.Category), r.Title, r.Content, r.GetEvidenceLinks(),
        StatusToApi(r.Status), r.ManagerNote, r.CreatedAtUtc, r.HandledAtUtc,
        forManager ? r.ReporterName : null, forManager ? r.ReporterEmail : null);

    internal static async Task<Dictionary<Guid, string>> EventNamesAsync(
        IRaceEventRepository events, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in ids.Distinct())
        {
            var race = await events.GetByIdAsync(id, ct);
            names[id] = race?.Name ?? string.Empty;
        }
        return names;
    }
}

/// <summary>Lượt đăng ký cho phép gửi báo cáo: đã xác nhận hoặc đã hoàn thành.</summary>
internal static class ReportEligibility
{
    public static async Task<Domain.Registrations.EventRegistration?> FindAsync(
        IEventRegistrationRepository registrations, Guid userId, Guid eventId, CancellationToken ct)
        => (await registrations.ListByRunnerAsync(userId, ct))
            .Where(r => r.EventId == eventId && (r.RequiresTicketClaim ? !r.TicketSuspended : !r.IsProxy) && r.Status is RegistrationStatus.Confirmed or RegistrationStatus.Finished)
            .OrderBy(r => r.CreatedAtUtc)
            .FirstOrDefault();
}

// ── VĐV gửi / xem báo cáo của mình ─────────────────────────────────────────

public sealed record CreateEventReportCommand(
    Guid EventId, string Category, string Title, string Content, IReadOnlyList<string>? EvidenceLinks)
    : IRequest<EventReportDto>;

public sealed class CreateEventReportCommandValidator : AbstractValidator<CreateEventReportCommand>
{
    public CreateEventReportCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Category).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(EventReport.MaxTitleLength);
        RuleFor(x => x.Content).NotEmpty().MaximumLength(EventReport.MaxContentLength);
        RuleFor(x => x.EvidenceLinks!.Count).LessThanOrEqualTo(EventReport.MaxEvidenceLinks)
            .When(x => x.EvidenceLinks is not null);
    }
}

public sealed class CreateEventReportCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventReportRepository reports,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) : IRequestHandler<CreateEventReportCommand, EventReportDto>
{
    public async Task<EventReportDto> Handle(CreateEventReportCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var registration = await ReportEligibility.FindAsync(registrations, userId, race.Id, cancellationToken)
            ?? throw new DomainException("Chỉ VĐV đã đăng ký giải này mới gửi được báo cáo.");
        if (await reports.CountOpenAsync(race.Id, userId, cancellationToken) >= EventReport.MaxOpenPerUserAndEvent)
            throw new DomainException(
                $"Bạn đang có {EventReport.MaxOpenPerUserAndEvent} báo cáo chưa xử lý cho giải này. Vui lòng chờ Manager phản hồi.");

        var report = EventReport.Create(
            race.Id, userId, registration.Id, registration.FullName, registration.Email,
            EventReportCategories.Parse(request.Category), request.Title, request.Content, request.EvidenceLinks,
            clock.GetUtcNow().UtcDateTime);
        await reports.AddAsync(report, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new EventReportSubmittedIntegrationEvent(report.Id, race.Id, race.Name, userId, EventReportCategories.ToApi(report.Category)),
            cancellationToken);
        return EventReportCategories.ToDto(report, race.Name, forManager: false);
    }
}

public sealed record GetMyEventReportsQuery(Guid EventId) : IRequest<MyEventReportsDto>;

public sealed class GetMyEventReportsQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventReportRepository reports,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetMyEventReportsQuery, MyEventReportsDto>
{
    public async Task<MyEventReportsDto> Handle(GetMyEventReportsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var mine = await reports.ListMineAsync(userId, race.Id, cancellationToken);

        string? reason = null;
        if (await ReportEligibility.FindAsync(registrations, userId, race.Id, cancellationToken) is null)
            reason = "Chỉ VĐV đã đăng ký giải này mới gửi được báo cáo.";
        else if (mine.Count(r => r.Status == EventReportStatus.Open) >= EventReport.MaxOpenPerUserAndEvent)
            reason = $"Bạn đang có {EventReport.MaxOpenPerUserAndEvent} báo cáo chưa xử lý cho giải này.";

        return new MyEventReportsDto(
            reason is null, reason, mine.Select(r => EventReportCategories.ToDto(r, race.Name, forManager: false)).ToList());
    }
}

// ── Manager ────────────────────────────────────────────────────────────────

public sealed record ListManagerEventReportsQuery(string? Status, Guid? EventId, string? Search, int Page = 1, int PageSize = 20)
    : IRequest<ManagerEventReportPageDto>;

public sealed class ListManagerEventReportsQueryValidator : AbstractValidator<ListManagerEventReportsQuery>
{
    public ListManagerEventReportsQueryValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(200);
    }
}

public sealed class ListManagerEventReportsQueryHandler(IEventReportRepository reports, IRaceEventRepository events)
    : IRequestHandler<ListManagerEventReportsQuery, ManagerEventReportPageDto>
{
    public async Task<ManagerEventReportPageDto> Handle(ListManagerEventReportsQuery request, CancellationToken cancellationToken)
    {
        EventReportStatus? status = (request.Status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "" or "all" => null,
            "open" => EventReportStatus.Open,
            "resolved" => EventReportStatus.Resolved,
            "dismissed" => EventReportStatus.Dismissed,
            _ => throw new DomainException("Trạng thái báo cáo không hợp lệ.")
        };
        var (items, total, open) = await reports.SearchAsync(
            status, request.EventId, request.Search, request.Page, request.PageSize, cancellationToken);
        var names = await EventReportCategories.EventNamesAsync(events, items.Select(i => i.EventId), cancellationToken);
        return new ManagerEventReportPageDto(
            items.Select(r => EventReportCategories.ToDto(r, names[r.EventId], forManager: true)).ToList(),
            total, open, request.Page, request.PageSize);
    }
}

public sealed record HandleEventReportCommand(Guid ReportId, string Decision, string Note) : IRequest<EventReportDto>;

public sealed class HandleEventReportCommandValidator : AbstractValidator<HandleEventReportCommand>
{
    public HandleEventReportCommandValidator()
    {
        RuleFor(x => x.ReportId).NotEmpty();
        RuleFor(x => x.Decision).NotEmpty();
        RuleFor(x => x.Note).NotEmpty().MaximumLength(EventReport.MaxNoteLength);
    }
}

public sealed class HandleEventReportCommandHandler(
    IEventReportRepository reports,
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) : IRequestHandler<HandleEventReportCommand, EventReportDto>
{
    public async Task<EventReportDto> Handle(HandleEventReportCommand request, CancellationToken cancellationToken)
    {
        var managerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var report = await reports.GetByIdAsync(request.ReportId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy báo cáo.");
        var decision = request.Decision.Trim().ToLowerInvariant() switch
        {
            "resolved" => EventReportStatus.Resolved,
            "dismissed" => EventReportStatus.Dismissed,
            _ => throw new DomainException("Quyết định phải là resolved hoặc dismissed.")
        };

        report.Handle(decision, managerId, request.Note, clock.GetUtcNow().UtcDateTime);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new EventReportHandledIntegrationEvent(report.Id, report.EventId, managerId, EventReportCategories.StatusToApi(decision), report.ManagerNote),
            cancellationToken);
        var race = await events.GetByIdAsync(report.EventId, cancellationToken);
        return EventReportCategories.ToDto(report, race?.Name ?? string.Empty, forManager: true);
    }
}
