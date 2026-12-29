using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

public sealed class SimulationHistoryEntityTests
{
    private static readonly DateTime Start = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CreateActive_persists_valid_finish_history()
    {
        var details = ValidDetails();
        var result = ValidResult(details);

        Assert.Equal(SimulationRunResultStatus.Active, result.Status);
        Assert.Equal(2, result.RecordedCheckpointCount);
        Assert.Equal(Start.AddSeconds(30), result.FinishedAtUtc);
        Assert.All(details, detail => Assert.Equal(result.Id, detail.SimulationRunResultId));
        Assert.Equal(Start.AddTicks(10_000_010), details[1].PassedAtUtc);
    }

    [Fact]
    public void CreateActive_rejects_empty_ids_nan_and_invalid_counts()
    {
        Assert.Throws<DomainException>(() => ValidResult(ValidDetails(), runId: Guid.Empty));
        Assert.Throws<DomainException>(() => ValidResult(ValidDetails(), distanceKm: double.NaN));
        Assert.Throws<DomainException>(() => ValidResult(ValidDetails(), distanceKm: double.PositiveInfinity));
        Assert.Throws<DomainException>(() => ValidResult(ValidDetails(), expected: 1));
        Assert.Throws<DomainException>(() => ValidResult(ValidDetails(), bib: " "));
        Assert.Throws<DomainException>(() => SimulationRunCheckpointHistory.Create(
            "cp", null, "CP", "cp", double.NaN, 0, 1, Start, Start));
        Assert.Throws<DomainException>(() => SimulationRunCheckpointHistory.Create(
            "cp", null, "CP", "cp", 1, 0, -1, Start, Start));
    }

    [Fact]
    public void CreateActive_rejects_duplicate_checkpoint_or_sequence_and_time_going_backwards()
    {
        var first = Detail("start", 0, 0, "Start", 0);
        var duplicateId = Detail("start", 1, 10, "Finish", 5);
        Assert.Throws<DomainException>(() => ValidResult([first, duplicateId]));

        var duplicateSeq = Detail("finish", 0, 10, "Finish", 5);
        Assert.Throws<DomainException>(() => ValidResult([first, duplicateSeq]));

        var backwards = Detail("finish", 1, 0, "Finish", 5);
        var laterStart = Detail("start", 0, 5, "Start", 0);
        Assert.Throws<DomainException>(() => ValidResult([laterStart, backwards]));
    }

    [Fact]
    public void Lifecycle_allows_only_active_to_invalidated_or_superseded()
    {
        var result = ValidResult(ValidDetails());
        result.Invalidate(Start.AddMinutes(1), Guid.NewGuid(), "leaderboard-deleted");
        Assert.Equal(SimulationRunResultStatus.Invalidated, result.Status);
        Assert.NotNull(result.InvalidatedAtUtc);
        Assert.Throws<DomainException>(() => result.Invalidate(Start.AddMinutes(2), null, null));
        Assert.Throws<DomainException>(() => result.Supersede(Start.AddMinutes(2), null));

        var other = ValidResult(ValidDetails());
        other.Supersede(Start.AddMinutes(1), null);
        Assert.Equal(SimulationRunResultStatus.Superseded, other.Status);
        Assert.Null(other.SupersededByResultId);
        Assert.Throws<DomainException>(() => other.Supersede(Start.AddMinutes(2), Guid.NewGuid()));
        Assert.Throws<DomainException>(() => other.Invalidate(Start.AddMinutes(2), null, null));
    }

    [Fact]
    public void Clock_adds_microseconds_without_using_wall_clock()
    {
        var passed = SimulationHistoryClock.AddMicroseconds(Start, 1_000_001);
        Assert.Equal(Start.AddTicks(10_000_010), passed);
        Assert.Equal(DateTimeKind.Utc, passed.Kind);
        Assert.Throws<DomainException>(() => SimulationHistoryClock.AddMicroseconds(Start, -1));
    }

    private static SimulationRunResult ValidResult(
        IReadOnlyList<SimulationRunCheckpointHistory> details,
        Guid? runId = null,
        double distanceKm = 5,
        int expected = 2,
        string bib = "BIB1")
        => SimulationRunResult.CreateActive(
            runId ?? Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            bib,
            "Runner",
            distanceKm,
            30,
            30_000_000,
            Start,
            Start.AddMinutes(5),
            Guid.NewGuid(),
            7,
            expected,
            details);

    private static List<SimulationRunCheckpointHistory> ValidDetails()
        =>
        [
            Detail("start", 0, 0, "Start", 0),
            Detail("finish", 1, 1_000_001, "Finish", 5)
        ];

    private static SimulationRunCheckpointHistory Detail(
        string externalId, int sequence, long micros, string type, double km)
        => SimulationRunCheckpointHistory.Create(
            externalId, null, externalId, type, km, sequence, micros, Start, Start);
}
