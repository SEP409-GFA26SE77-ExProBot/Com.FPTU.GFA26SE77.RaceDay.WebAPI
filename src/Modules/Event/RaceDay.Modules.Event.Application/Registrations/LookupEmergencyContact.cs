using System.Text.Json;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record RunnerEmergencyContactDto(string BibNumber, string RunnerName, string DistanceName,
    string? EmergencyContactName, string? EmergencyContactPhone, string? EmergencyContactRelationship,
    bool WaiverAccepted, DateTime? WaiverAcceptedAtUtc,
    Guid RegistrationId, Guid EventId, Guid DistanceId, double DistanceKm,
    string Email, string Phone, DateOnly? DateOfBirth, string? Gender, string? IdNumber,
    string? BloodType, IReadOnlyList<string>? MedicalCodes,
    string? HealthCertFileName, string? HealthCertUrl,
    string? ShirtType, string? ShirtSize, string? ShirtColor,
    string Status, string RaceStatus, bool IsProxy, DateTime? CheckedInAtUtc, DateTime? FinishedAtUtc,
    string? Medication = null)
{
    public static RunnerEmergencyContactDto FromRegistration(EventRegistration reg, string distanceName, double distanceKm)
    {
        string[]? codes;
        try
        {
            codes = JsonSerializer.Deserialize<string[]>(reg.MedicalCodesJson);
        }
        catch (JsonException)
        {
            // Preserve access to emergency contacts when a legacy declaration is unreadable.
            codes = null;
        }

        return new(reg.BibNumber!, reg.FullName, distanceName, reg.EmergencyName, reg.EmergencyPhone, null,
            reg.LiabilityAccepted, reg.LiabilityAcceptedAtUtc, reg.Id, reg.EventId, reg.DistanceId, distanceKm,
            reg.Email, reg.Phone, reg.DateOfBirth, reg.Gender, reg.IdNumber,
            reg.BloodType, codes, reg.HealthCertFileName, reg.HealthCertUrl,
            reg.ShirtType, reg.ShirtSize, reg.ShirtColor, RegistrationDtoMapper.ToApiStatus(reg.Status),
            RegistrationDtoMapper.ToApiRaceStatus(reg.RaceStatus), reg.IsProxy, reg.CheckedInAtUtc, reg.FinishedAtUtc,
            reg.Medication);
    }
}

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
