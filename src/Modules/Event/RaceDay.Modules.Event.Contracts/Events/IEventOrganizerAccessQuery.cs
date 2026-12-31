namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>Cross-module read: Device/Map verify event ownership.</summary>
public interface IEventOrganizerAccessQuery
{
    Task<EventOrganizerAccessInfo?> GetAsync(Guid eventId, CancellationToken cancellationToken = default);
}

public sealed record EventOrganizerAccessInfo(
    Guid EventId,
    Guid OrganizerUserId,
    /// <summary>RaceEventStatus name (Draft, Approved, RegistrationOpen, …).</summary>
    string Status,
    string Name,
    DateTimeOffset? StartsAtUtc = null,
    DateTimeOffset? StaffCheckInOpensAtUtc = null,
    DateTimeOffset? StaffCheckInClosesAtUtc = null,
    /// <summary>Own check-in windows of the distances, on top of the common window above.</summary>
    IReadOnlyList<EventCheckInWindow>? DistanceCheckIns = null);

public sealed record EventCheckInWindow(DateTimeOffset OpensAtUtc, DateTimeOffset ClosesAtUtc);
