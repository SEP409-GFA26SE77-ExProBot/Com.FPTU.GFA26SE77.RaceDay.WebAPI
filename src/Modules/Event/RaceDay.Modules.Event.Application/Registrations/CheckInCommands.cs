using System.Text.Json;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Một trong ba cách tra VĐV: Bib, IdNumber (CCCD/hộ chiếu VĐV đã khai khi đăng ký) hoặc QrPayload.
/// Nhận kit: ProxyName + ProxyIdNumber khi người khác nhận hộ; OutsideWindowReason khi staff phát ngoài giờ nhận kit;
/// CapturedAtUtc = lúc quét thật cho lượt đồng bộ offline (chấp nhận trong 24 giờ qua).
/// </summary>
public sealed record CheckInRequestDto(
    Guid EventId,
    string? Bib,
    string? QrPayload,
    string? IdNumber = null,
    string? ProxyName = null,
    string? ProxyIdNumber = null,
    string? OutsideWindowReason = null,
    DateTime? CapturedAtUtc = null,
    bool ConfirmPresence = false);

public sealed record CheckInResultDto(
    Guid RegistrationId,
    Guid EventId,
    string BibNumber,
    string FullName,
    string Status,
    DateTime CheckedInAtUtc,
    bool AlreadyCheckedIn,
    string? DistanceLabel,
    double? DistanceKm,
    string? ShirtType = null,
    string? ShirtSize = null,
    string? ShirtColor = null,
    string? ProxyName = null,
    /// <summary>4 số cuối CCCD người nhận hộ (không trả đủ số).</summary>
    string? ProxyIdNumberLast4 = null,
    bool OutsideWindow = false,
    string? OutsideWindowReason = null,
    /// <summary>Set once staff press «Xác nhận đã nhận kit» (POST /check-in/{registrationId}/kit).</summary>
    DateTime? KitCollectedAtUtc = null,
    Guid? GroupId = null,
    bool IsProxy = false,
    bool RequiresTicketClaim = false);

public sealed record CheckInRegistrationCommand(
    Guid EventId,
    string? Bib,
    string? QrPayload,
    string? IdNumber = null,
    string? ProxyName = null,
    string? ProxyIdNumber = null,
    string? OutsideWindowReason = null,
    DateTime? CapturedAtUtc = null,
    bool ConfirmPresence = false) : IRequest<CheckInResultDto>;

public sealed class CheckInRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus? eventBus = null) : IRequestHandler<CheckInRegistrationCommand, CheckInResultDto>
{
    /// <summary>Offline scans synced later keep their real time, within this age.</summary>
    public static readonly TimeSpan MaxCapturedAge = TimeSpan.FromHours(24);

    public async Task<CheckInResultDto> Handle(
        CheckInRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (request.EventId == Guid.Empty)
        {
            throw new DomainException("Thiếu eventId.");
        }

        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var organizerOrAdmin = currentUser.IsAdmin || race.OrganizerUserId == userId;
        var allowed = organizerOrAdmin
            || await staff.ExistsActiveStaffUserAsync(request.EventId, userId, cancellationToken);
        if (!allowed)
        {
            throw new DomainException("Bạn không có quyền check-in giải này.");
        }

        var reg = await ResolveRegistrationAsync(
            registrations,
            request.EventId,
            request.Bib,
            request.QrPayload,
            request.IdNumber,
            cancellationToken);

        var now = DateTime.UtcNow;
        var at = request.CapturedAtUtc is { } captured
                 && captured.ToUniversalTime() <= now.AddMinutes(1)
                 && captured.ToUniversalTime() >= now - MaxCapturedAge
            ? DateTime.SpecifyKind(captured.ToUniversalTime(), DateTimeKind.Utc)
            : now;
        if (reg.RequiresTicketClaim)
        {
            if (!request.ConfirmPresence || request.ProxyName is not null || request.ProxyIdNumber is not null)
                throw new DomainException("Cần xác nhận VĐV có mặt bằng giao diện check-in mới.");
            if (race.Status == RaceEventStatus.Cancelled)
                throw new DomainException("Giải đã hủy.");
            var marked = reg.ConfirmPresence(userId, at);
            if (marked)
                await unitOfWork.SaveChangesAsync(cancellationToken);
            var course = race.GetDistance(reg.DistanceId);
            return new CheckInResultDto(reg.Id, reg.EventId, reg.BibNumber!, reg.FullName,
                RegistrationDtoMapper.ToApiStatus(reg.Status), reg.PresentAtUtc!.Value, !marked,
                course.Name, course.DistanceKm, reg.ShirtType, reg.ShirtSize, reg.ShirtColor,
                KitCollectedAtUtc: reg.KitCollectedAtUtc, GroupId: reg.GroupId, IsProxy: reg.IsProxy, RequiresTicketClaim: true);
        }

        var window = KitPickupPolicy.Resolve(race);
        var outside = !window.Contains(at);
        var reason = string.IsNullOrWhiteSpace(request.OutsideWindowReason) ? null : request.OutsideWindowReason.Trim();
        if (reg.CheckedInAtUtc is null && outside && reason is null && !organizerOrAdmin)
        {
            throw new DomainException(
                $"Ngoài giờ nhận kit ({KitPickupPolicy.ToLocalText(window.OpensAtUtc)?.Replace('T', ' ')} → "
                + $"{KitPickupPolicy.ToLocalText(window.ClosesAtUtc)?.Replace('T', ' ')}). Nhập lý do để vẫn phát kit.",
                KitPickupPolicy.OutsideWindowCode);
        }

        var proxyId = CheckInRegistrationCommandHandler.NormalizeIdNumber(request.ProxyIdNumber);
        var firstTime = reg.CheckIn(userId, at, request.ProxyName, proxyId, outside ? reason : null);
        if (firstTime)
        {
            registrations.Update(reg);
            if (eventBus is not null)
            {
                await eventBus.PublishAsync(new KitCollectedIntegrationEvent(
                    reg.Id,
                    reg.EventId,
                    reg.BibNumber ?? string.Empty,
                    userId,
                    reg.CheckedInAtUtc!.Value,
                    reg.KitProxyName,
                    reg.KitProxyIdNumber is { Length: >= 4 } pid ? pid[^4..] : null,
                    outside,
                    reg.KitOutsideWindowReason), cancellationToken);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        string? distanceLabel = null;
        double? distanceKm = null;
        try
        {
            var distance = race.GetDistance(reg.DistanceId);
            distanceLabel = $"{distance.Type} · {distance.Name}";
            distanceKm = distance.DistanceKm;
        }
        catch
        {
            /* ignore */
        }

        return new CheckInResultDto(
            reg.Id,
            reg.EventId,
            reg.BibNumber ?? string.Empty,
            reg.FullName,
            RegistrationDtoMapper.ToApiStatus(reg.Status),
            reg.CheckedInAtUtc!.Value,
            AlreadyCheckedIn: !firstTime,
            distanceLabel,
            distanceKm,
            reg.ShirtType,
            reg.ShirtSize,
            reg.ShirtColor,
            reg.KitProxyName,
            reg.KitProxyIdNumber is { Length: >= 4 } last ? last[^4..] : null,
            OutsideWindow: !window.Contains(reg.CheckedInAtUtc!.Value),
            reg.KitOutsideWindowReason,
            reg.KitCollectedAtUtc,
            reg.GroupId,
            reg.IsProxy);
    }

    internal static async Task<EventRegistration> ResolveRegistrationAsync(
        IEventRegistrationRepository registrations,
        Guid eventId,
        string? bib,
        string? qrPayload,
        string? idNumber,
        CancellationToken cancellationToken)
    {
        var trimmedBib = bib?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedBib))
        {
            return await registrations.GetByEventAndBibAsync(eventId, trimmedBib, cancellationToken)
                ?? throw new DomainException($"Không tìm thấy BIB {trimmedBib} trên giải này.");
        }

        var normalizedId = NormalizeIdNumber(idNumber);
        if (normalizedId is not null)
        {
            return await ResolveByIdNumberAsync(registrations, eventId, normalizedId, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(qrPayload))
        {
            throw new DomainException("Cần BIB, số CCCD hoặc qrPayload.");
        }

        Guid qrEvent, qrUser, qrRegistration, qrRevision;
        string? qrBib, sig;
        try
        {
            using var doc = JsonDocument.Parse(qrPayload);
            var root = doc.RootElement;
            qrEvent = ReadGuid(root, "event_id");
            qrRegistration = ReadGuid(root, "registration_id");
            qrRevision = ReadGuid(root, "revision");
            qrUser = ReadGuid(root, "user_id");
            qrBib = ReadString(root, "bib");
            sig = ReadString(root, "sig");
        }
        catch (Exception)
        {
            throw new DomainException("qrPayload không hợp lệ.");
        }

        if (qrEvent != Guid.Empty && qrEvent != eventId)
        {
            throw new DomainException("QR không thuộc giải đang check-in.");
        }

        if (qrRegistration != Guid.Empty)
        {
            var ticket = await registrations.GetByIdAsync(qrRegistration, cancellationToken);
            if (ticket is null || !ticket.RequiresTicketClaim || !ticket.CanUseClaimedTicket
                || ticket.EventId != eventId || qrEvent != eventId || ticket.TicketRevision != qrRevision
                || ticket.BibNumber != qrBib || !TicketQr.IsClaimValid(ticket, sig))
                throw new DomainException(InvalidTicketQr);
            return ticket;
        }

        // QR vé phải có chữ ký HMAC (TicketQr) — chặn QR tự tạo từ số BIB.
        if (qrEvent == Guid.Empty || qrUser == Guid.Empty || string.IsNullOrWhiteSpace(qrBib)
            || !TicketQr.IsValid(qrEvent, qrBib, qrUser, sig))
        {
            throw new DomainException(InvalidTicketQr);
        }

        var reg = await registrations.GetByEventAndBibAsync(eventId, qrBib, cancellationToken)
            ?? throw new DomainException($"Không tìm thấy BIB {qrBib} trên giải này.");
        if (reg.RequiresTicketClaim || reg.UserId != qrUser)
        {
            throw new DomainException(InvalidTicketQr);
        }

        return reg;
    }

    public const string InvalidTicketQr =
        "QR vé không hợp lệ hoặc đã bị chỉnh sửa. Nhập BIB hoặc CCCD để check-in.";

    private static Guid ReadGuid(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el)) return Guid.Empty;
        return el.ValueKind == JsonValueKind.String && Guid.TryParse(el.GetString(), out var g) ? g : Guid.Empty;
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString()?.Trim() : null;

    /// <summary>Bỏ khoảng trắng / dấu chấm / gạch nối staff gõ thêm; null khi trống.</summary>
    internal static string? NormalizeIdNumber(string? idNumber)
    {
        if (string.IsNullOrWhiteSpace(idNumber))
        {
            return null;
        }

        var compact = new string(idNumber.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-')).ToArray());
        if (compact.Length is < 6 or > 30)
        {
            throw new DomainException("Số CCCD / giấy tờ không hợp lệ.");
        }

        return compact.ToUpperInvariant();
    }

    /// <summary>
    /// Tra theo số CCCD/giấy tờ VĐV khai khi đăng ký. Ưu tiên đăng ký Confirmed; nhiều đăng ký Confirmed trùng số
    /// (hai tài khoản khai cùng CCCD) thì không tự chọn mà yêu cầu dùng BIB/QR.
    /// </summary>
    private static async Task<EventRegistration> ResolveByIdNumberAsync(
        IEventRegistrationRepository registrations,
        Guid eventId,
        string idNumber,
        CancellationToken cancellationToken)
    {
        var matches = await registrations.ListByEventAndIdNumberAsync(eventId, idNumber, cancellationToken);
        if (matches.Count == 0)
        {
            throw new DomainException("Không tìm thấy đăng ký nào khớp số CCCD này trên giải.");
        }

        var confirmed = matches.Where(r => r.Status == RegistrationStatus.Confirmed).ToList();
        if (confirmed.Count > 1)
        {
            throw new DomainException("Có nhiều đăng ký cùng số CCCD trên giải. Vui lòng check-in bằng BIB hoặc QR.");
        }

        // Không có bản Confirmed → trả bản mới nhất để CheckIn báo đúng trạng thái (chưa thanh toán, đã huỷ…).
        return confirmed.SingleOrDefault() ?? matches.OrderByDescending(r => r.CreatedAtUtc).First();
    }
}

public sealed record CheckInListItemDto(
    Guid RegistrationId,
    string BibNumber,
    string FullName,
    string Status,
    bool CheckedIn,
    DateTime? CheckedInAtUtc,
    string? DistanceLabel,
    double? DistanceKm,
    string RaceStatus = "not_started",
    DateTime? KitCollectedAtUtc = null,
    /// <summary>Runner pressed «Chưa nhận kit».</summary>
    DateTime? KitNotReceivedReportedAtUtc = null,
    Guid? GroupId = null,
    bool IsProxy = false,
    bool RequiresTicketClaim = false);

public sealed record ListEventCheckInsQuery(Guid EventId, Guid? GroupId = null)
    : IRequest<IReadOnlyList<CheckInListItemDto>>;

public sealed class ListEventCheckInsQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListEventCheckInsQuery, IReadOnlyList<CheckInListItemDto>>
{
    public async Task<IReadOnlyList<CheckInListItemDto>> Handle(
        ListEventCheckInsQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (request.EventId == Guid.Empty)
        {
            throw new DomainException("Thiếu eventId.");
        }

        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var allowed = currentUser.IsAdmin
            || race.OrganizerUserId == userId
            || await staff.ExistsActiveStaffUserAsync(request.EventId, userId, cancellationToken);
        if (!allowed)
        {
            throw new DomainException("Bạn không có quyền xem check-in giải này.");
        }

        var items = await registrations.ListByEventAsync(request.EventId, cancellationToken);
        return items
            .Where(r => request.GroupId is { } groupId
                ? r.GroupId == groupId
                : r.Status == RegistrationStatus.Confirmed)
            .Select(r =>
            {
                string? distanceLabel = null;
                double? distanceKm = null;
                try
                {
                    var d = race.GetDistance(r.DistanceId);
                    distanceLabel = $"{d.Type} · {d.Name}";
                    distanceKm = d.DistanceKm;
                }
                catch
                {
                    /* ignore */
                }

                return new CheckInListItemDto(
                    r.Id,
                    r.BibNumber ?? string.Empty,
                    r.FullName,
                    RegistrationDtoMapper.ToApiStatus(r.Status),
                    CheckedIn: r.AttendanceAtUtc is not null,
                    r.AttendanceAtUtc,
                    distanceLabel,
                    distanceKm,
                    RegistrationDtoMapper.ToApiRaceStatus(r.RaceStatus),
                    r.KitCollectedAtUtc,
                    r.KitNotReceivedReportedAtUtc,
                    r.GroupId,
                    r.IsProxy, r.RequiresTicketClaim);
            })
            .OrderByDescending(x => x.CheckedInAtUtc.HasValue)
            .ThenByDescending(x => x.CheckedInAtUtc)
            .ThenBy(x => x.BibNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
