using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record KitPhotoPolicy(bool Required)
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static string? ContentType(byte[] photo)
    {
        var bytes = photo.AsSpan();
        if (bytes.Length > MaxBytes) return null;
        if (bytes.Length > 8 && bytes.StartsWith(new byte[] { 0xff, 0xd8, 0xff })
            && bytes.EndsWith(new byte[] { 0xff, 0xd9 }))
            return "image/jpeg";
        if (bytes.Length > 24 && bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && bytes.EndsWith(new byte[] { 73, 69, 78, 68, 174, 66, 96, 130 }))
            return "image/png";
        return null;
    }
}

public sealed record KitPhotoDto(byte[] Bytes, string ContentType);
public sealed record KitPhotoUpload(Guid Key, byte[] Bytes)
{
    public bool StorageAttempted { get; internal set; }
}

public sealed record GetKitPhotoQuery(Guid RegistrationId, bool Resolution = false) : IRequest<KitPhotoDto?>;

public sealed class GetKitPhotoQueryHandler(
    IEventRegistrationRepository registrations,
    IRaceEventRepository events,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser,
    IKitPhotoStorage storage) : IRequestHandler<GetKitPhotoQuery, KitPhotoDto?>
{
    public async Task<KitPhotoDto?> Handle(GetKitPhotoQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) return null;
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken);
        if (reg is null) return null;
        var key = request.Resolution ? reg.KitSupportPhotoKey : reg.KitPhotoKey;
        var expires = request.Resolution ? reg.KitSupportPhotoExpiresAtUtc : reg.KitPhotoExpiresAtUtc;
        if (!key.HasValue || expires is null || expires <= DateTime.UtcNow) return null;

        if (reg.RunnerUserId != userId && !currentUser.IsAdmin)
        {
            var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
            if (race is null) return null;
            if (race.OrganizerUserId != userId)
            {
                var assignments = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
                if (!assignments.Any(a => a.EventId == reg.EventId && a.UserId == userId
                    && a.Status == EventStaffStatus.Active && a.Role == EventStaffRole.RaceStaff))
                    return null;
            }
        }

        var bytes = await storage.ReadAsync(key.Value, cancellationToken);
        return bytes is not null && KitPhotoPolicy.ContentType(bytes) is { } contentType
            ? new KitPhotoDto(bytes, contentType)
            : null;
    }
}
