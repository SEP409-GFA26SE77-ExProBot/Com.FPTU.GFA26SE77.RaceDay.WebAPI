using System.Globalization;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.KitPickup;

/// <param name="OpensAtUtc">Effective window (configured or default). Null when the event has no start time.</param>
/// <param name="ConfiguredOpensAt">What the organizer saved ("yyyy-MM-ddTHH:mm", Vietnam time); null = default.</param>
public sealed record KitPickupInfoDto(
    DateTime? OpensAtUtc,
    DateTime? ClosesAtUtc,
    string? OpensAtLocal,
    string? ClosesAtLocal,
    string? Location,
    bool IsDefault,
    string? ConfiguredOpensAt,
    string? ConfiguredClosesAt);

/// <summary>Organizer of the event, Admin or active staff of the event.</summary>
public sealed record GetKitPickupQuery(Guid EventId) : IRequest<KitPickupInfoDto>;

public sealed class GetKitPickupQueryHandler(
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetKitPickupQuery, KitPickupInfoDto>
{
    public async Task<KitPickupInfoDto> Handle(GetKitPickupQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var allowed = currentUser.IsAdmin
            || race.OrganizerUserId == userId
            || await staff.ExistsActiveStaffUserAsync(request.EventId, userId, cancellationToken);
        if (!allowed)
        {
            throw new DomainException("Bạn không có quyền xem thông tin nhận kit của giải này.");
        }

        var full = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken) ?? race;
        return Describe(full);
    }

    internal static KitPickupInfoDto Describe(RaceEvent race)
    {
        var window = KitPickupPolicy.Resolve(race);
        return new KitPickupInfoDto(
            window.OpensAtUtc,
            window.ClosesAtUtc,
            KitPickupPolicy.ToLocalText(window.OpensAtUtc),
            KitPickupPolicy.ToLocalText(window.ClosesAtUtc),
            window.Location,
            window.IsDefault,
            race.KitPickupOpensAt?.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
            race.KitPickupClosesAt?.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));
    }
}

public sealed record OpenSimulationRunnerCheckInCommand(Guid EventId) : IRequest<KitPickupInfoDto>;

public sealed class OpenSimulationRunnerCheckInCommandHandler(
    IRaceEventRepository events,
    IEventUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    ISimulationDemoGate gate,
    TimeProvider clock) : IRequestHandler<OpenSimulationRunnerCheckInCommand, KitPickupInfoDto>
{
    public async Task<KitPickupInfoDto> Handle(OpenSimulationRunnerCheckInCommand request, CancellationToken cancellationToken)
    {
        if (!gate.Enabled)
            throw new DomainException("Mô phỏng chưa được bật trên máy chủ.");

        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (race.OrganizerUserId != currentUser.UserId)
            throw new DomainException("Bạn không phải chủ giải này.");
        if (race.Status is RaceEventStatus.Completed or RaceEventStatus.Cancelled or RaceEventStatus.Suspended)
            throw new DomainException("Giải đã kết thúc, bị huỷ hoặc bị đình chỉ: không mở được check-in.");

        var now = clock.GetUtcNow().UtcDateTime;
        var window = KitPickupPolicy.Resolve(race);
        if (window.ClosesAtUtc.HasValue && window.Contains(now))
            return GetKitPickupQueryHandler.Describe(race);

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(now, RaceLocalTime.Zone);
        var opens = localNow.AddTicks(-(localNow.Ticks % TimeSpan.TicksPerMinute));
        race.SetKitPickup(opens, opens.AddHours(1), race.KitPickupLocation);
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return GetKitPickupQueryHandler.Describe(race);
    }
}

/// <param name="OpensAt">"yyyy-MM-ddTHH:mm" Vietnam time; null together with ClosesAt = default window.</param>
public sealed record UpdateKitPickupRequest(string? OpensAt, string? ClosesAt, string? Location);

public sealed record UpdateKitPickupCommand(Guid EventId, UpdateKitPickupRequest Body) : IRequest<KitPickupInfoDto>;

public sealed class UpdateKitPickupCommandHandler(
    IRaceEventRepository events,
    IEventUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    ISender sender) : IRequestHandler<UpdateKitPickupCommand, KitPickupInfoDto>
{
    private static readonly string[] Formats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd HH:mm"];

    public async Task<KitPickupInfoDto> Handle(UpdateKitPickupCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        race.SetKitPickup(Parse(request.Body.OpensAt), Parse(request.Body.ClosesAt), request.Body.Location);
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await sender.Send(new GetKitPickupQuery(request.EventId), cancellationToken);
    }

    private static DateTime? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParseExact(value.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        }

        throw new DomainException("Giờ nhận kit phải có dạng yyyy-MM-ddTHH:mm (giờ Việt Nam).");
    }
}
