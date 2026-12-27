using RaceDay.Modules.Simulation.Domain;

namespace RaceDay.Modules.Simulation.Application;

/// <summary>
/// Derived realtime progress for one athlete. Computed at snapshot map time from engine state.
/// </summary>
public readonly record struct SimulationAthleteProgress(
    double ProgressPercentage,
    double RemainingKm,
    double? PaceMinutesPerKm,
    int PassedCheckpointCount,
    int TotalCheckpointCount,
    string? LastCheckpointId,
    string? NextCheckpointId);

public static class SimulationAthleteProgressCalculator
{
    public static SimulationAthleteProgress Compute(
        double courseKm,
        double speedKmh,
        AthleteMotion motion,
        SimulationPhase phase,
        double distanceKm,
        IReadOnlyList<SimulationCourseCheckpoint> checkpoints,
        IReadOnlyList<SimulationSplit> splits,
        int nextIndex)
    {
        var passed = splits.Count;
        var total = checkpoints.Count;
        var lastId = passed == 0 ? null : splits[passed - 1].CheckpointId;
        return new SimulationAthleteProgress(
            ProgressPercentage(courseKm, distanceKm),
            RemainingKm(courseKm, distanceKm),
            PaceMinutesPerKm(speedKmh, motion, phase),
            passed,
            total,
            lastId,
            NextCheckpointId(motion, checkpoints, nextIndex));
    }

    public static double ProgressPercentage(double courseKm, double distanceKm)
    {
        if (!double.IsFinite(distanceKm) || distanceKm <= 0)
        {
            return 0;
        }

        var course = double.IsFinite(courseKm) ? courseKm : 0;
        var percentage = course / distanceKm * 100d;
        if (!double.IsFinite(percentage))
        {
            return 0;
        }

        if (percentage < 0)
        {
            return 0;
        }

        return percentage > 100 ? 100 : percentage;
    }

    public static double RemainingKm(double courseKm, double distanceKm)
    {
        var distance = double.IsFinite(distanceKm) ? distanceKm : 0;
        var course = double.IsFinite(courseKm) ? courseKm : 0;
        var remaining = distance - course;
        if (!double.IsFinite(remaining) || remaining < 0)
        {
            return 0;
        }

        return remaining;
    }

    /// <summary>
    /// Instantaneous pace from engine <paramref name="speedKmh"/>.
    /// Null when the runner has not started, has stopped, or speed is not a positive finite value.
    /// Pause keeps the speed the engine held at pause, so pace stays defined.
    /// Playback rate is not applied: speed is already simulated km/h.
    /// </summary>
    public static double? PaceMinutesPerKm(double speedKmh, AthleteMotion motion, SimulationPhase phase)
    {
        if (phase is SimulationPhase.Ready || motion != AthleteMotion.Racing)
        {
            return null;
        }

        if (!double.IsFinite(speedKmh) || speedKmh <= 0)
        {
            return null;
        }

        var pace = 60d / speedKmh;
        return double.IsFinite(pace) ? pace : null;
    }

    public static string? NextCheckpointId(
        AthleteMotion motion,
        IReadOnlyList<SimulationCourseCheckpoint> checkpoints,
        int nextIndex)
    {
        if (motion is AthleteMotion.Finished or AthleteMotion.Dnf or AthleteMotion.Dns or AthleteMotion.Dq)
        {
            return null;
        }

        if (nextIndex < 0 || nextIndex >= checkpoints.Count)
        {
            return null;
        }

        return checkpoints[nextIndex].Id;
    }
}
