namespace RaceDay.Modules.Event.Contracts.Finance;

public sealed record OrganizerRegistrationInfo(Guid RegistrationId, Guid EventId, string EventName,
    string DistanceName, string RegistrantName, string RegistrantEmail);

/// <summary>Includes cancelled/refunded registrations to preserve historical cash flow.</summary>
public interface IOrganizerRegistrationScopeQuery
{
    Task<IReadOnlyList<Guid>> ListIdsAsync(Guid organizerId, Guid? eventId, CancellationToken ct);
    Task<IReadOnlyList<OrganizerRegistrationInfo>> ReadDetailsAsync(Guid organizerId,
        IReadOnlyList<Guid> registrationIds, CancellationToken ct);
}
