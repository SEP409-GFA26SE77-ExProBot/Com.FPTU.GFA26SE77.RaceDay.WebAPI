using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Domain;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationAthleteProgressCalculatorTests
{
    private static readonly SimulationCourseCheckpoint[] Course =
    [
        new("start", "Start", 0, 0, 0, "start"),
        new("cp-2.7", "CP 2.7", 2.7, 0, 0, "cp"),
        new("cp-5", "CP 5", 5, 0, 0, "cp"),
        new("cp-7.5", "CP 7.5", 7.5, 0, 0, "cp"),
        new("finish", "Finish", 10, 0, 0, "finish")
    ];

    [Fact]
    public void A03_B01_C03_Runner_at_3_5km_on_10km_course_matches_the_example()
    {
        var splits = new SimulationSplit[]
        {
            new("start", "Start", 0, 0),
            new("cp-2.7", "CP 2.7", 2.7, 1_000_000)
        };

        var progress = SimulationAthleteProgressCalculator.Compute(
            3.5, 10, AthleteMotion.Racing, SimulationPhase.Running, 10, Course, splits, 2);

        Assert.Equal(35, progress.ProgressPercentage);
        Assert.Equal(6.5, progress.RemainingKm);
        Assert.Equal(6, progress.PaceMinutesPerKm);
        Assert.Equal(2, progress.PassedCheckpointCount);
        Assert.Equal(5, progress.TotalCheckpointCount);
        Assert.Equal("cp-2.7", progress.LastCheckpointId);
        Assert.Equal("cp-5", progress.NextCheckpointId);
    }

    [Theory]
    [InlineData(12, 5)]
    [InlineData(10, 6)]
    public void B01_B02_Pace_is_sixty_over_speed(double speed, double expected)
        => Assert.Equal(expected, SimulationAthleteProgressCalculator.PaceMinutesPerKm(
            speed, AthleteMotion.Racing, SimulationPhase.Running));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void B03_A07_Non_positive_or_non_finite_speed_has_no_pace(double speed)
        => Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(
            speed, AthleteMotion.Racing, SimulationPhase.Running));

    [Fact]
    public void A05_A06_A07_Progress_and_remaining_stay_finite_and_inside_bounds()
    {
        Assert.Equal(0, SimulationAthleteProgressCalculator.ProgressPercentage(-4, 10));
        Assert.Equal(100, SimulationAthleteProgressCalculator.ProgressPercentage(12, 10));
        Assert.Equal(0, SimulationAthleteProgressCalculator.ProgressPercentage(double.NaN, 10));
        Assert.Equal(0, SimulationAthleteProgressCalculator.ProgressPercentage(3, 0));
        Assert.Equal(0, SimulationAthleteProgressCalculator.ProgressPercentage(3, double.PositiveInfinity));
        Assert.True(double.IsFinite(SimulationAthleteProgressCalculator.ProgressPercentage(3.5, 10)));

        Assert.Equal(0, SimulationAthleteProgressCalculator.RemainingKm(12, 10));
        Assert.Equal(0, SimulationAthleteProgressCalculator.RemainingKm(3, double.NaN));
        Assert.Equal(10, SimulationAthleteProgressCalculator.RemainingKm(double.NaN, 10));
        Assert.True(double.IsFinite(SimulationAthleteProgressCalculator.RemainingKm(3.5, 10)));
    }

    [Fact]
    public void C10_Next_checkpoint_does_not_read_past_the_course()
    {
        Assert.Null(SimulationAthleteProgressCalculator.NextCheckpointId(AthleteMotion.Racing, Course, 5));
        Assert.Null(SimulationAthleteProgressCalculator.NextCheckpointId(AthleteMotion.Racing, Course, -1));
        Assert.Equal("start", SimulationAthleteProgressCalculator.NextCheckpointId(AthleteMotion.Racing, Course, 0));
        Assert.Null(SimulationAthleteProgressCalculator.NextCheckpointId(AthleteMotion.Finished, Course, 5));
        Assert.Null(SimulationAthleteProgressCalculator.NextCheckpointId(AthleteMotion.Dnf, Course, 2));
    }

    [Fact]
    public void B04_B05_B06_Pace_is_null_before_start_and_after_the_runner_stops()
    {
        Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(10, AthleteMotion.Racing, SimulationPhase.Ready));
        Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(10, AthleteMotion.Finished, SimulationPhase.Finished));
        Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(10, AthleteMotion.Dnf, SimulationPhase.Running));
        Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(0, AthleteMotion.Dns, SimulationPhase.Ready));
        Assert.Null(SimulationAthleteProgressCalculator.PaceMinutesPerKm(10, AthleteMotion.Dq, SimulationPhase.Running));
        Assert.Equal(6, SimulationAthleteProgressCalculator.PaceMinutesPerKm(10, AthleteMotion.Racing, SimulationPhase.Paused));
    }
}
