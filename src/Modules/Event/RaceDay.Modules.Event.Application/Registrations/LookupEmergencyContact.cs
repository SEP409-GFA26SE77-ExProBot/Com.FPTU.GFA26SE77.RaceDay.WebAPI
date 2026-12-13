using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record RunnerEmergencyContactDto(string BibNumber, string RunnerName, string DistanceName,
    string? EmergencyContactName, string? EmergencyContactPhone, string? EmergencyContactRelationship,
    bool WaiverAccepted);

public enum ContactLookupStatus { Forbidden, NotFound, Ambiguous, Found }
public sealed record ContactLookupResult(ContactLookupStatus Status, RunnerEmergencyContactDto? Contact = null);
public sealed record LookupEmergencyContactQuery(Guid EventId, string BibNumber, Guid? DistanceId)
    : IRequest<ContactLookupResult>;

public sealed class LookupEmergencyContactQueryHandler(IEventStaffMemberRepository staff,
    IEventRegistrationRepository registrations, ICurrentUserAccessor currentUser)
    : IRequestHandler<LookupEmergencyContactQuery, ContactLookupResult>
{
    public async Task<ContactLookupResult> Handle(LookupEmergencyContactQuery request, CancellationToken ct)
    {
        if (currentUser.UserId is not Guid userId || userId == Guid.Empty)
            return new(ContactLookupStatus.Forbidden);

        var assignments = await staff.ListActiveByUserIdAsync(userId, ct);
        if (!assignments.Any(x => x.EventId == request.EventId && x.UserId == userId
            && x.Status == EventStaffStatus.Active && x.Role == EventStaffRole.RaceStaff))
            return new(ContactLookupStatus.Forbidden);

        var matches = await registrations.LookupEmergencyContactsAsync(
            request.EventId, request.BibNumber.Trim(), request.DistanceId, ct);
        return matches.Count switch
        {
            0 => new(ContactLookupStatus.NotFound),
            1 => new(ContactLookupStatus.Found, matches[0]),
            _ => new(ContactLookupStatus.Ambiguous)
        };
    }
}
