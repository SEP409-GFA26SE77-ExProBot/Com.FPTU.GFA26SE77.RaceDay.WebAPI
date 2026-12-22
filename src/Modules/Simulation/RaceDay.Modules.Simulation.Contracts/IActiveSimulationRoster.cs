namespace RaceDay.Modules.Simulation.Contracts;

/// <summary>
/// Read-only membership of the in-memory simulation run that currently protects Auto DNS.
/// Lookups are per event, distance and registration. A missing, ended or expired run protects nobody.
/// </summary>
public interface IActiveSimulationRoster
{
    /// <summary>
    /// True when <paramref name="registrationId"/> belongs to the live protected run of this event and distance.
    /// Does not copy the athlete list.
    /// </summary>
    bool IsProtected(Guid eventId, Guid distanceId, Guid registrationId);

    /// <summary>
    /// Immutable protection view for one slot. Null when no live session occupies the slot.
    /// The registration set is the runners still protected, not the full session roster.
    /// </summary>
    ActiveSimulationProtection? GetProtection(Guid eventId, Guid distanceId);
}

/// <summary>Point-in-time protection of one event/distance slot.</summary>
public sealed record ActiveSimulationProtection(
    Guid EventId,
    Guid DistanceId,
    Guid RunId,
    int Generation,
    bool Active,
    bool Expired,
    DateTime? ExpiresAtUtc,
    IReadOnlySet<Guid> RegistrationIds);
