using RaceDay.Modules.Simulation.Domain;

namespace RaceDay.Modules.Simulation.Application;

/// <summary>
/// Auto DNS protection windows. Real server time, never simulation time or playback rate.
/// Change the three idle timeouts here; Running has no idle timeout while the engine is advancing.
/// </summary>
public static class SimulationProtectionTimeouts
{
    public static readonly TimeSpan Ready = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan Paused = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan FinishedUncommitted = TimeSpan.FromMinutes(30);
}

public readonly record struct SimulationProtectionState(
    bool Active,
    bool Expired,
    DateTime? ExpiresAtUtc);

public static class SimulationProtection
{
    public static SimulationProtectionState Evaluate(
        SimulationPhase phase,
        DateTime anchorUtc,
        DateTime nowUtc)
    {
        if (phase == SimulationPhase.Running)
        {
            return new SimulationProtectionState(true, false, null);
        }

        var timeout = phase switch
        {
            SimulationPhase.Ready => SimulationProtectionTimeouts.Ready,
            SimulationPhase.Paused => SimulationProtectionTimeouts.Paused,
            SimulationPhase.Finished => SimulationProtectionTimeouts.FinishedUncommitted,
            _ => TimeSpan.Zero
        };

        var expires = DateTime.SpecifyKind(anchorUtc, DateTimeKind.Utc) + timeout;
        var expired = nowUtc >= expires;
        return new SimulationProtectionState(!expired, expired, expires);
    }
}
