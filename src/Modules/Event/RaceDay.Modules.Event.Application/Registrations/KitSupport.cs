using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record KitSupportDto(Guid RegistrationId, string BibNumber, string FullName,
    string? DistanceLabel, string Status, DateTime ReportedAtUtc, string? Note,
    DateTime? KitCollectedAtUtc, bool HasKitPhoto, DateTime? ResolvedAtUtc,
    Guid? ResolvedByUserId, string? Outcome, string? ResolutionNote, bool HasResolutionPhoto, string? ResolvedByName)
{
    public static KitSupportDto? From(EventRegistration r, string? distanceLabel = null) =>
        r.KitNotReceivedReportedAtUtc is not { } reported ? null : new(r.Id, r.BibNumber ?? "", r.FullName,
            distanceLabel, r.KitSupportResolvedAtUtc is null ? "pending" : "resolved", reported,
            r.KitNotReceivedNote, r.KitCollectedAtUtc, r.HasKitPhoto(DateTime.UtcNow),
            r.KitSupportResolvedAtUtc, r.KitSupportResolvedByUserId, r.KitSupportOutcome,
            r.KitSupportResolutionNote, r.KitSupportPhotoKey.HasValue && r.KitSupportPhotoExpiresAtUtc > DateTime.UtcNow,
            r.KitSupportResolvedByName);
}

internal static class KitSupportAccess
{
    public static async Task<RaceEvent> RequireAsync(Guid eventId, IRaceEventRepository events,
        IEventStaffMemberRepository staff, ICurrentUserAccessor current, CancellationToken ct)
    {
        var userId = current.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, ct)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!current.IsAdmin && race.OrganizerUserId != userId)
        {
            var assignments = await staff.ListActiveByUserIdAsync(userId, ct);
            if (!assignments.Any(a => a.EventId == eventId && a.UserId == userId
                && a.Status == EventStaffStatus.Active && a.Role == EventStaffRole.RaceStaff))
                throw new DomainException("Bạn không có quyền xử lý hỗ trợ kit của giải này.");
        }
        return race;
    }
}

public sealed record ListKitSupportQuery(Guid EventId) : IRequest<IReadOnlyList<KitSupportDto>>;

public sealed class ListKitSupportQueryHandler(IRaceEventRepository events,
    IEventRegistrationRepository registrations, IEventStaffMemberRepository staff, ICurrentUserAccessor current)
    : IRequestHandler<ListKitSupportQuery, IReadOnlyList<KitSupportDto>>
{
    public async Task<IReadOnlyList<KitSupportDto>> Handle(ListKitSupportQuery request, CancellationToken ct)
    {
        var race = await KitSupportAccess.RequireAsync(request.EventId, events, staff, current, ct);
        var rows = await registrations.ListByEventAsync(request.EventId, ct);
        return rows.Where(r => r.KitNotReceivedReportedAtUtc.HasValue)
            .Select(r => KitSupportDto.From(r, race.Distances.FirstOrDefault(d => d.Id == r.DistanceId)?.Name)!)
            .OrderBy(r => r.ResolvedAtUtc.HasValue).ThenBy(r => r.ReportedAtUtc).ToList();
    }
}

public sealed record ResolveKitSupportCommand(Guid EventId, Guid RegistrationId, string Outcome,
    string? Note, KitPhotoUpload? Photo = null) : IRequest<KitSupportDto>;

public sealed class ResolveKitSupportCommandHandler(IRaceEventRepository events,
    IEventRegistrationRepository registrations, IEventStaffMemberRepository staff,
    ICurrentUserAccessor current, IEventUnitOfWork unitOfWork, IKitPhotoStorage storage)
    : IRequestHandler<ResolveKitSupportCommand, KitSupportDto>
{
    public async Task<KitSupportDto> Handle(ResolveKitSupportCommand request, CancellationToken ct)
    {
        var race = await KitSupportAccess.RequireAsync(request.EventId, events, staff, current, ct);
        var reg = await registrations.GetByIdAsync(request.RegistrationId, ct)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        if (reg.EventId != request.EventId) throw new DomainException("Đăng ký không thuộc giải này.");
        var now = DateTime.UtcNow;
        if (request.Outcome == "supplemented")
        {
            if (race.Status == RaceEventStatus.Cancelled) throw new DomainException("Giải đã hủy.");
            KitPickupPolicy.EnsureWithinWindow(race, race.GetDistance(reg.DistanceId), now, "trao bổ sung kit");
        }
        if (request.Photo is { } image && KitPhotoPolicy.ContentType(image.Bytes) is null)
            throw new DomainException("Ảnh phải là JPEG hoặc PNG và tối đa 2 MB.");
        if (request.Photo is not null && request.Outcome != "supplemented")
            throw new DomainException("Chỉ đính kèm ảnh khi trao bổ sung kit.");
        var raceEnd = RaceLocalTime.ToUtc((race.EndDate ?? race.EventDate).AddDays(1), TimeOnly.MinValue);
        var actorName = await RaceStatusAccess.EnsureCanManageAsync(race, current.UserId!.Value, current, staff, ct);
        reg.ResolveKitSupport(current.UserId!.Value, request.Outcome, request.Note, now,
            request.Photo?.Key, request.Photo is null ? null : (raceEnd > now ? raceEnd : now).AddDays(30),
            actorName ?? "Quản trị viên");
        if (request.Photo is { } photo)
        {
            photo.StorageAttempted = true;
            await storage.SaveAsync(photo.Key, photo.Bytes, ct);
        }
        registrations.Update(reg);
        await unitOfWork.SaveChangesAsync(ct);
        return KitSupportDto.From(reg)!;
    }
}
