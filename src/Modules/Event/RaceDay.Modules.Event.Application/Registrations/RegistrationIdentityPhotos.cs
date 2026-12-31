using System.Text;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>Ảnh giấy tờ của người giữ vé, dùng khi đối chiếu ở bước check-in.</summary>
public static class RegistrationIdentity
{
    public const string PhotoClosedCode = "IDENTITY_PHOTO_CLOSED";

    /// <summary>
    /// Tài khoản của người chạy. Null với vé đăng ký hộ kiểu cũ (vé gắn với tài khoản trưởng nhóm, không phải người chạy)
    /// và vé đang tạm khóa: hai loại này coi như chưa có ảnh.
    /// </summary>
    public static Guid? RunnerAccount(EventRegistration reg)
        => reg is { IsHeldByRunner: true, TicketSuspended: false } ? reg.RunnerUserId : null;

    /// <summary>Ảnh chỉ mở được trong giờ check-in của cự ly. Cự ly chưa có giờ xuất phát thì chỉ trong ngày thi đấu.</summary>
    public static void EnsurePhotoOpen(RaceEvent race, EventDistance distance, DateTime nowUtc)
    {
        distance.EnsureCheckInOpen(nowUtc);
        var window = KitPickupPolicy.Resolve(race, distance);
        var open = window is { OpensAtUtc: not null, ClosesAtUtc: not null }
            ? window.Contains(nowUtc)
            : RaceLocalTime.Today(nowUtc) == distance.StartsOn(race.EventDate);
        if (!open)
            throw new DomainException($"Chỉ xem được ảnh giấy tờ trong giờ check-in của cự ly «{distance.Name}».", PhotoClosedCode);
    }

    /// <summary>
    /// Các ô trên vé khác với QR của CCCD, theo tên trong <see cref="ProfileFields"/>. Ô nào một bên không có thì bỏ qua.
    /// Khớp chỉ cho biết chữ trên vé giống chữ trong QR, không chứng minh thẻ là thật: staff vẫn phải so mặt với ảnh.
    /// </summary>
    public static IReadOnlyList<string> Mismatches(EventRegistration reg, IdentityQrFields card)
    {
        var different = new List<string>();
        if (Differs(NormalizeName(reg.FullName), NormalizeName(card.FullName))) different.Add(ProfileFields.FullName);
        if (reg.DateOfBirth is { } onTicket && card.DateOfBirth is { } onCard && onTicket != onCard) different.Add(ProfileFields.DateOfBirth);
        if (Differs(NormalizeGender(reg.Gender), NormalizeGender(card.Gender))) different.Add(ProfileFields.Gender);
        if (Differs(RunnerIdNumber.Normalize(reg.IdNumber), RunnerIdNumber.Normalize(card.IdNumber))) different.Add(ProfileFields.IdNumber);
        return different;
    }

    private static bool Differs(string? onTicket, string? onCard) => onTicket is not null && onCard is not null && onTicket != onCard;

    private static string? NormalizeName(string? name)
        => string.IsNullOrWhiteSpace(name) ? null
            : string.Join(' ', name.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .ToUpperInvariant();

    private static string? NormalizeGender(string? gender)
        => gender?.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant() switch
        {
            "male" or "nam" => "male",
            "female" or "nữ" or "nu" => "female",
            _ => null
        };
}

/// <summary>Staff mở ảnh giấy tờ của VĐV để so với người thật. Null khi không có quyền hoặc chưa có ảnh.</summary>
public sealed record GetRegistrationIdentityPhotoQuery(Guid RegistrationId) : IRequest<byte[]?>;

public sealed class GetRegistrationIdentityPhotoQueryHandler(
    IEventRegistrationRepository registrations,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IIdentityPhotoQuery photos,
    IEventBus eventBus) : IRequestHandler<GetRegistrationIdentityPhotoQuery, byte[]?>
{
    public async Task<byte[]?> Handle(GetRegistrationIdentityPhotoQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) return null;
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken);
        if (reg is null) return null;
        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        if (race is null) return null;

        var viewer = race.OrganizerUserId == userId ? "organizer" : currentUser.IsAdmin ? "admin" : "staff";
        if (viewer == "staff")
        {
            var assignments = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
            if (!assignments.Any(a => a.EventId == reg.EventId && a.UserId == userId
                && a.Status == EventStaffStatus.Active && a.Role == EventStaffRole.RaceStaff))
                return null;
        }

        if (RegistrationIdentity.RunnerAccount(reg) is not { } runnerId) return null;
        if (reg.Status != RegistrationStatus.Confirmed)
            throw new DomainException("Chỉ xem được ảnh giấy tờ của vé đã xác nhận.", RegistrationIdentity.PhotoClosedCode);
        if (race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId) is not { } distance) return null;
        RegistrationIdentity.EnsurePhotoOpen(race, distance, DateTime.UtcNow);

        var photo = await photos.ReadAsync(runnerId, cancellationToken);
        if (photo is null) return null;
        await EventAudit.PublishAsync(eventBus, EventAudit.IdentityPhotoViewed, userId, "Registration", reg.Id,
            new { reg.EventId, reg.BibNumber, runnerUserId = runnerId, viewer }, cancellationToken);
        return photo;
    }
}
