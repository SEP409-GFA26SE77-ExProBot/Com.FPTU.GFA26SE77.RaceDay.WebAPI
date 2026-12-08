using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

// Race-staff page "Ghi nhận DNS/DNF/DQ": staff types a BIB, sees "BIB-Họ tên", picks a status and a reason,
// and sees every decision already recorded in the event.

/// <summary>Result of a BIB lookup. <see cref="Label"/> is "BIB-Họ tên".</summary>
public sealed record RaceStatusRunnerDto(string BibNumber, string FullName, string Label, string RaceStatus);

public sealed record LookupRaceStatusRunnerQuery(Guid EventId, string Bib) : IRequest<RaceStatusRunnerDto>;

/// <summary>Body of POST /api/v1/event/race-status.</summary>
public sealed record RecordRaceStatusRequest(Guid EventId, string Bib, string Status, string Reason);

public sealed record RecordRaceStatusByBibCommand(Guid EventId, string Bib, string Status, string Reason)
    : IRequest<RaceStatusEntryDto>;

/// <summary>One recorded decision. Source: manual (staff/BTC), auto (system DNS / broom wagon), simulation.</summary>
public sealed record RaceStatusEntryDto(string BibNumber, string FullName, string Label, string PreviousStatus,
    string RaceStatus, string Reason, DateTime ChangedAtUtc, string Source, string? ChangedByName, bool ChangedByMe);

public sealed record ListEventRaceStatusQuery(Guid EventId) : IRequest<IReadOnlyList<RaceStatusEntryDto>>;

public sealed class RecordRaceStatusByBibCommandValidator : AbstractValidator<RecordRaceStatusByBibCommand>
{
    public RecordRaceStatusByBibCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Bib).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Status).Must(x => x?.Trim().ToLowerInvariant() is "dns" or "dnf" or "dq")
            .WithMessage("Trạng thái phải là dns, dnf hoặc dq.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}

internal static class RaceStatusRunners
{
    public static string Label(string bib, string fullName) => $"{bib}-{fullName.Trim()}";

    public static async Task<(RaceEvent Race, Guid UserId, string? ActorName)> LoadAuthorizedAsync(Guid eventId,
        IRaceEventRepository events, IEventStaffMemberRepository staff, ICurrentUserAccessor currentUser,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? Guid.Empty;
        if (userId == Guid.Empty) throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var actorName = await RaceStatusAccess.EnsureCanManageAsync(race, userId, currentUser, staff, cancellationToken);
        return (race, userId, actorName);
    }

    public static async Task<EventRegistration> FindByBibAsync(Guid eventId, string bib,
        IEventRegistrationRepository registrations, CancellationToken cancellationToken)
    {
        var trimmed = (bib ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new DomainException("Vui lòng nhập BIB.");
        var reg = await registrations.GetByEventAndBibAsync(eventId, trimmed, cancellationToken);
        if (reg is null || reg.Status is not (RegistrationStatus.Confirmed or RegistrationStatus.Finished))
            throw new DomainException($"Không tìm thấy VĐV có BIB {trimmed} trong giải này.");
        return reg;
    }
}

public sealed class LookupRaceStatusRunnerQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser) : IRequestHandler<LookupRaceStatusRunnerQuery, RaceStatusRunnerDto>
{
    public async Task<RaceStatusRunnerDto> Handle(LookupRaceStatusRunnerQuery request, CancellationToken cancellationToken)
    {
        await RaceStatusRunners.LoadAuthorizedAsync(request.EventId, events, staff, currentUser, cancellationToken);
        var reg = await RaceStatusRunners.FindByBibAsync(request.EventId, request.Bib, registrations, cancellationToken);
        var bib = reg.BibNumber ?? request.Bib.Trim();
        return new RaceStatusRunnerDto(bib, reg.FullName, RaceStatusRunners.Label(bib, reg.FullName),
            RegistrationDtoMapper.ToApiRaceStatus(reg.RaceStatus));
    }
}

public sealed class RecordRaceStatusByBibCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    ISender sender) : IRequestHandler<RecordRaceStatusByBibCommand, RaceStatusEntryDto>
{
    public async Task<RaceStatusEntryDto> Handle(RecordRaceStatusByBibCommand request, CancellationToken cancellationToken)
    {
        var (_, userId, actorName) = await RaceStatusRunners.LoadAuthorizedAsync(
            request.EventId, events, staff, currentUser, cancellationToken);
        var reg = await RaceStatusRunners.FindByBibAsync(request.EventId, request.Bib, registrations, cancellationToken);
        // Same rules, audit and notifications as the registration-id flow.
        var change = await sender.Send(
            new ChangeRaceStatusCommand(request.EventId, reg.Id, request.Status, request.Reason), cancellationToken);
        var bib = change.BibNumber ?? reg.BibNumber ?? request.Bib.Trim();
        return new RaceStatusEntryDto(bib, reg.FullName, RaceStatusRunners.Label(bib, reg.FullName),
            change.PreviousStatus, change.RaceStatus, change.Reason, change.ChangedAtUtc, "manual",
            actorName, change.ChangedByUserId == userId);
    }
}

public sealed class ListEventRaceStatusQueryHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    IRaceStatusChangeRepository changes,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListEventRaceStatusQuery, IReadOnlyList<RaceStatusEntryDto>>
{
    private const int MaxRows = 500;

    public async Task<IReadOnlyList<RaceStatusEntryDto>> Handle(ListEventRaceStatusQuery request, CancellationToken cancellationToken)
    {
        var (race, userId, _) = await RaceStatusRunners.LoadAuthorizedAsync(
            request.EventId, events, staff, currentUser, cancellationToken);
        var rows = await changes.ListByEventAsync(request.EventId, MaxRows, cancellationToken);
        return rows.Select(row =>
        {
            var c = row.Change;
            var bib = row.BibNumber ?? string.Empty;
            var source = c.SimulationRunId.HasValue ? "simulation" : c.ChangedByUserId == Guid.Empty ? "auto" : "manual";
            var byName = row.ChangedByStaffName
                ?? (c.ChangedByUserId == race.OrganizerUserId ? race.Organizer.Name : null);
            return new RaceStatusEntryDto(bib, row.RunnerName, RaceStatusRunners.Label(bib, row.RunnerName),
                RegistrationDtoMapper.ToApiRaceStatus(c.PreviousStatus), RegistrationDtoMapper.ToApiRaceStatus(c.Status),
                c.Reason, c.ChangedAtUtc, source, byName, c.ChangedByUserId == userId);
        }).ToList();
    }
}
