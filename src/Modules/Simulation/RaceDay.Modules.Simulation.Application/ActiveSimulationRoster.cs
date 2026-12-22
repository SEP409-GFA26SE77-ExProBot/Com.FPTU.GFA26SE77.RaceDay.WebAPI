using RaceDay.Modules.Simulation.Contracts;

namespace RaceDay.Modules.Simulation.Application;

/// <summary>Reads protection from <see cref="SimulationSessionBook"/>, the session source of truth.</summary>
public sealed class ActiveSimulationRoster(SimulationSessionBook book) : IActiveSimulationRoster
{
    public bool IsProtected(Guid eventId, Guid distanceId, Guid registrationId)
        => book.IsProtected(eventId, distanceId, registrationId);

    public ActiveSimulationProtection? GetProtection(Guid eventId, Guid distanceId)
        => book.GetProtection(eventId, distanceId);
}
