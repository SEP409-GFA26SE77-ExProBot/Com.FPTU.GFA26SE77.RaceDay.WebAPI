using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record CheckInPreviewDto(
    Guid RegistrationId,
    Guid EventId,
    string BibNumber,
    string FullName,
    string? IdNumber,
    string Status,
    bool CheckedIn,
    DateTime? CheckedInAtUtc,
    string? DistanceLabel,
    double? DistanceKm,
    string? ShirtType,
    string? ShirtSize,
    string? ShirtColor,
    Guid? GroupId = null,
    bool IsProxy = false,
    bool RequiresTicketClaim = false,
    bool CanConfirmPresence = true,
    DateTime? KitCollectedAtUtc = null,
    DateOnly? DateOfBirth = null,
    string? Gender = null,
    /// <summary>Người giữ vé có ảnh giấy tờ trong hồ sơ. Ảnh lấy ở GET registrations/{id}/identity-photo.</summary>
    bool HasIdentityPhoto = false,
    string? IdentityDocumentType = null,
    bool IsGuardianDocument = false,
    /// <summary>Ảnh CCCD đọc được QR nên đã so được với vé.</summary>
    bool IdentityQrRead = false,
    /// <summary>Các ô trên vé khác với QR của CCCD: fullName, dateOfBirth, gender, idNumber.</summary>
    IReadOnlyList<string>? IdentityMismatches = null);

public sealed record PreviewCheckInQuery(Guid EventId, string? Bib, string? QrPayload, string? IdNumber = null)
    : IRequest<CheckInPreviewDto>;

public sealed class PreviewCheckInQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IIdentityPhotoQuery? identityPhotos = null) : IRequestHandler<PreviewCheckInQuery, CheckInPreviewDto>
{
    public async Task<CheckInPreviewDto> Handle(PreviewCheckInQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (request.EventId == Guid.Empty) throw new DomainException("Thiếu eventId.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var allowed = currentUser.IsAdmin || race.OrganizerUserId == userId
            || await staff.ExistsActiveStaffUserAsync(request.EventId, userId, cancellationToken);
        if (!allowed) throw new DomainException("Bạn không có quyền check-in giải này.");

        var reg = await CheckInRegistrationCommandHandler.ResolveRegistrationAsync(
            registrations, request.EventId, request.Bib, request.QrPayload, request.IdNumber, cancellationToken);
        if (reg.Status != RegistrationStatus.Confirmed)
            throw new DomainException("Chỉ VĐV đã được duyệt (confirmed) mới check-in được.");
        reg.EnsureCanCheckIn();
        if (string.IsNullOrWhiteSpace(reg.BibNumber)) throw new DomainException("Đăng ký chưa có số BIB.");

        var distance = race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId);
        if (reg.CheckedInAtUtc is null)
            distance?.EnsureCheckInOpen(DateTime.UtcNow);

        var identity = identityPhotos is not null && RegistrationIdentity.RunnerAccount(reg) is { } runnerId
            ? await identityPhotos.GetAsync(runnerId, cancellationToken) : null;

        return new CheckInPreviewDto(
            reg.Id, reg.EventId, reg.BibNumber, reg.FullName, reg.IdNumber,
            RegistrationDtoMapper.ToApiStatus(reg.Status), reg.AttendanceAtUtc is not null, reg.AttendanceAtUtc,
            distance is null ? null : $"{distance.Type} · {distance.Name}", distance?.DistanceKm,
            reg.ShirtType, reg.ShirtSize, reg.ShirtColor,
            reg.GroupId, reg.IsProxy, reg.RequiresTicketClaim,
            !reg.RequiresTicketClaim || reg.CanUseClaimedTicket, reg.KitCollectedAtUtc,
            reg.DateOfBirth, reg.Gender,
            identity is not null, identity?.DocumentType, identity?.IsGuardianDocument ?? false,
            identity?.Qr is not null, identity?.Qr is { } card ? RegistrationIdentity.Mismatches(reg, card) : []);
    }
}
