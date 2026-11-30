using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events.Suspensions;

public sealed record SuspensionAppealDto(
    Guid Id,
    string Message,
    IReadOnlyList<string> EvidenceLinks,
    DateTime SubmittedAtUtc,
    string Status,
    DateTime? DecidedAtUtc,
    string? DecisionNote);

public sealed record SuspensionRecordDto(
    Guid Id,
    string Reason,
    DateTime SuspendedAtUtc,
    string PreviousStatus,
    string Status,
    DateTime? LiftedAtUtc,
    IReadOnlyList<SuspensionAppealDto> Appeals);

/// <summary>
/// Cho banner + trang kháng cáo của BTC. Kind: "manager" (Manager đình chỉ, kháng cáo được),
/// "package-expired" (khoá do hết hạn gói, không kháng cáo), null khi giải không bị đình chỉ.
/// </summary>
public sealed record OrganizerSuspensionDto(
    Guid EventId,
    string EventName,
    bool Suspended,
    string? Kind,
    string? Reason,
    DateTime? SuspendedAtUtc,
    bool CanAppeal,
    bool HasPendingAppeal,
    IReadOnlyList<SuspensionAppealDto> Appeals);

public sealed record ManagerSuspensionDetailDto(
    Guid EventId,
    string EventName,
    string Location,
    string Date,
    string Status,
    string OrganizerName,
    string OrganizerEmail,
    string OrganizerPhone,
    int ActiveRunners,
    SuspensionRecordDto? Current,
    IReadOnlyList<SuspensionRecordDto> History);

internal static class SuspensionMapper
{
    public static string AppealStatus(SuspensionAppealStatus s) => s switch
    {
        SuspensionAppealStatus.Approved => "approved",
        SuspensionAppealStatus.Declined => "declined",
        _ => "pending"
    };

    public static SuspensionAppealDto ToDto(EventSuspensionAppeal a) => new(
        a.Id, a.Message, a.GetEvidenceLinks(), a.SubmittedAtUtc, AppealStatus(a.Status), a.DecidedAtUtc, a.DecisionNote);

    public static IReadOnlyList<SuspensionAppealDto> Appeals(EventSuspension s)
        => s.Appeals.OrderByDescending(a => a.SubmittedAtUtc).Select(ToDto).ToList();

    public static SuspensionRecordDto ToDto(EventSuspension s) => new(
        s.Id,
        s.Reason,
        s.SuspendedAtUtc,
        RaceEventDtoMapper.ToApiStatus(s.PreviousStatus),
        s.Status == EventSuspensionStatus.Active ? "active" : "lifted",
        s.LiftedAtUtc,
        Appeals(s));
}

// ── Manager: đình chỉ ───────────────────────────────────────────────────────

public sealed record SuspendRaceEventCommand(Guid EventId, string Reason) : IRequest<RaceEventDto>;

public sealed class SuspendRaceEventCommandValidator : AbstractValidator<SuspendRaceEventCommand>
{
    public SuspendRaceEventCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(EventSuspension.MaxReasonLength);
    }
}

/// <summary>Manager đình chỉ giải: lưu lần đình chỉ (để BTC kháng cáo) + audit <see cref="RaceEventSuspendedIntegrationEvent"/>.</summary>
public sealed class SuspendRaceEventCommandHandler(
    IRaceEventRepository events,
    IEventSuspensionRepository suspensions,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) : IRequestHandler<SuspendRaceEventCommand, RaceEventDto>
{
    public async Task<RaceEventDto> Handle(SuspendRaceEventCommand request, CancellationToken cancellationToken)
    {
        var actorId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var reason = request.Reason.Trim();
        var previous = race.SuspendByManager(reason);
        await suspensions.AddAsync(
            EventSuspension.Create(race.Id, previous, reason, actorId, clock.GetUtcNow().UtcDateTime), cancellationToken);
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new RaceEventSuspendedIntegrationEvent(race.Id, race.Name, race.OrganizerUserId, reason, actorId),
            cancellationToken);
        return RaceEventDtoMapper.ToDetail(race);
    }
}

// ── BTC: xem đình chỉ + gửi kháng cáo ──────────────────────────────────────

public sealed record GetOrganizerSuspensionQuery(Guid EventId) : IRequest<OrganizerSuspensionDto>;

public sealed class GetOrganizerSuspensionQueryHandler(
    IRaceEventRepository events,
    IEventSuspensionRepository suspensions,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetOrganizerSuspensionQuery, OrganizerSuspensionDto>
{
    public async Task<OrganizerSuspensionDto> Handle(GetOrganizerSuspensionQuery request, CancellationToken cancellationToken)
    {
        var race = await SuspensionAccess.LoadOwnedAsync(events, currentUser, request.EventId, cancellationToken);
        if (race.Status != RaceEventStatus.Suspended)
            return new OrganizerSuspensionDto(race.Id, race.Name, false, null, null, null, false, false, []);

        var active = await suspensions.GetActiveByEventAsync(race.Id, cancellationToken);
        if (active is null)
        {
            // Khoá tự động do hết hạn gói: không có lần đình chỉ của Manager nên không kháng cáo được.
            return new OrganizerSuspensionDto(race.Id, race.Name, true, "package-expired",
                "Gói tổ chức đã hết hạn.", race.PackageExpiresAtUtc, false, false, []);
        }

        var pending = active.PendingAppeal is not null;
        return new OrganizerSuspensionDto(
            race.Id, race.Name, true, "manager", active.Reason, active.SuspendedAtUtc,
            CanAppeal: !pending, HasPendingAppeal: pending, SuspensionMapper.Appeals(active));
    }
}

public sealed record SubmitSuspensionAppealCommand(Guid EventId, string Message, IReadOnlyList<string>? EvidenceLinks)
    : IRequest<OrganizerSuspensionDto>;

public sealed class SubmitSuspensionAppealCommandValidator : AbstractValidator<SubmitSuspensionAppealCommand>
{
    public SubmitSuspensionAppealCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Message).NotEmpty().MaximumLength(EventSuspensionAppeal.MaxMessageLength);
        RuleFor(x => x.EvidenceLinks!.Count).LessThanOrEqualTo(EventSuspensionAppeal.MaxEvidenceLinks)
            .When(x => x.EvidenceLinks is not null);
    }
}

public sealed class SubmitSuspensionAppealCommandHandler(
    IRaceEventRepository events,
    IEventSuspensionRepository suspensions,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock,
    ISender sender) : IRequestHandler<SubmitSuspensionAppealCommand, OrganizerSuspensionDto>
{
    public async Task<OrganizerSuspensionDto> Handle(SubmitSuspensionAppealCommand request, CancellationToken cancellationToken)
    {
        var race = await SuspensionAccess.LoadOwnedAsync(events, currentUser, request.EventId, cancellationToken);
        if (race.Status != RaceEventStatus.Suspended)
            throw new DomainException("Giải không bị đình chỉ.");

        var active = await suspensions.GetActiveByEventAsync(race.Id, cancellationToken)
            ?? throw new DomainException("Giải bị khoá do hết hạn gói tổ chức, không thể kháng cáo.");

        var appeal = active.SubmitAppeal(
            currentUser.UserId!.Value, request.Message, request.EvidenceLinks, clock.GetUtcNow().UtcDateTime);
        suspensions.AddAppeal(appeal);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new RaceEventSuspensionAppealedIntegrationEvent(race.Id, race.Name, appeal.Id, appeal.OrganizerUserId),
            cancellationToken);
        return await sender.Send(new GetOrganizerSuspensionQuery(race.Id), cancellationToken);
    }
}

internal static class SuspensionAccess
{
    public static async Task<RaceEvent> LoadOwnedAsync(
        IRaceEventRepository events, ICurrentUserAccessor currentUser, Guid eventId, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdAsync(eventId, ct) ?? throw new DomainException("Không tìm thấy giải.");
        if (race.OrganizerUserId != userId)
            throw new DomainException("Bạn không phải chủ giải này.");
        return race;
    }
}

// ── Manager: chi tiết + quyết định kháng cáo (chỉ nơi gỡ đình chỉ) ──────────

public sealed record GetManagerSuspensionDetailQuery(Guid EventId) : IRequest<ManagerSuspensionDetailDto>;

public sealed class GetManagerSuspensionDetailQueryHandler(
    IRaceEventRepository events,
    IEventSuspensionRepository suspensions) : IRequestHandler<GetManagerSuspensionDetailQuery, ManagerSuspensionDetailDto>
{
    public async Task<ManagerSuspensionDetailDto> Handle(GetManagerSuspensionDetailQuery request, CancellationToken cancellationToken)
    {
        var race = await events.GetByIdAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var all = await suspensions.ListByEventAsync(race.Id, cancellationToken);
        var current = race.Status == RaceEventStatus.Suspended
            ? all.FirstOrDefault(s => s.Status == EventSuspensionStatus.Active)
            : null;

        return new ManagerSuspensionDetailDto(
            race.Id,
            race.Name,
            race.Location,
            race.EventDate.ToString("yyyy-MM-dd"),
            RaceEventDtoMapper.ToApiStatus(race.Status),
            race.Organizer.Name,
            race.Organizer.Email,
            race.Organizer.Phone,
            race.ActiveRunners,
            current is null ? null : SuspensionMapper.ToDto(current),
            all.Where(s => s != current).Select(SuspensionMapper.ToDto).ToList());
    }
}

public sealed record DecideSuspensionAppealCommand(Guid AppealId, bool Approve, string? Note)
    : IRequest<ManagerSuspensionDetailDto>;

public sealed class DecideSuspensionAppealCommandValidator : AbstractValidator<DecideSuspensionAppealCommand>
{
    public DecideSuspensionAppealCommandValidator()
    {
        RuleFor(x => x.AppealId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(EventSuspension.MaxNoteLength);
        RuleFor(x => x.Note).NotEmpty().When(x => !x.Approve).WithMessage("Cần nhập lý do từ chối kháng cáo.");
    }
}

/// <summary>Approve = gỡ đình chỉ, khôi phục trạng thái trước đó. Decline = giữ đình chỉ, BTC được kháng cáo lại.</summary>
public sealed class DecideSuspensionAppealCommandHandler(
    IRaceEventRepository events,
    IEventSuspensionRepository suspensions,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock,
    ISender sender) : IRequestHandler<DecideSuspensionAppealCommand, ManagerSuspensionDetailDto>
{
    public async Task<ManagerSuspensionDetailDto> Handle(DecideSuspensionAppealCommand request, CancellationToken cancellationToken)
    {
        var managerId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var suspension = await suspensions.GetByAppealIdAsync(request.AppealId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đơn kháng cáo.");
        var race = await events.GetByIdAsync(suspension.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var now = clock.GetUtcNow().UtcDateTime;

        if (request.Approve)
        {
            var restoreTo = suspension.ApproveAppeal(request.AppealId, managerId, request.Note, now);
            race.LiftSuspension(restoreTo, now);
            events.Update(race);
        }
        else
        {
            suspension.DeclineAppeal(request.AppealId, managerId, request.Note!, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new RaceEventSuspensionAppealDecidedIntegrationEvent(
                race.Id, race.Name, race.OrganizerUserId, request.AppealId, request.Approve, request.Note?.Trim(), managerId),
            cancellationToken);
        return await sender.Send(new GetManagerSuspensionDetailQuery(race.Id), cancellationToken);
    }
}
