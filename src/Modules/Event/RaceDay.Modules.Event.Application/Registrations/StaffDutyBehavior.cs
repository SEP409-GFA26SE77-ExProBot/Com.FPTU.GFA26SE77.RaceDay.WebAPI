using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>Operational data and writes require staff attendance; owners and participants keep their own access.</summary>
public sealed class StaffDutyBehavior<TRequest, TResponse>(IStaffDutyQuery duty,
    ICurrentUserAccessor current, IRaceEventRepository events, IEventRegistrationRepository registrations)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        Guid? eventId = request switch
        {
            CheckInRegistrationCommand r => r.EventId,
            PreviewCheckInQuery r => r.EventId,
            ConfirmKitCollectedCommand r => r.EventId,
            ListEventCheckInsQuery r => r.EventId,
            ListEventRegistrationsQuery r => r.EventId,
            LookupEmergencyContactQuery r => r.EventId,
            ListKitSupportQuery r => r.EventId,
            ResolveKitSupportCommand r => r.EventId,
            _ => null
        };
        if (request is GetKitPhotoQuery photo)
        {
            var reg = await registrations.GetByIdAsync(photo.RegistrationId, ct);
            if (reg is not null && reg.RunnerUserId != current.UserId) eventId = reg.EventId;
        }
        if (request is GetRegistrationIdentityPhotoQuery identityPhoto)
        {
            eventId = (await registrations.GetByIdAsync(identityPhoto.RegistrationId, ct))?.EventId;
        }
        if (eventId is { } id && current.UserId is { } userId && !current.IsAdmin)
        {
            var race = await events.GetByIdWithDetailsAsync(id, ct);
            if (race is not null && race.OrganizerUserId != userId &&
                await duty.GetCheckedInAtAsync(id, userId, ct) is null)
                throw new DomainException("Bạn cần check-in nhân sự bằng QR của BTC trước khi bắt đầu làm việc.", "STAFF_CHECK_IN_REQUIRED");
        }
        return await next();
    }
}
