using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationProtectionTimeoutTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _otherDistance = Guid.Parse("22222222-2222-2222-2222-222222222223");
    private readonly Guid _otherEvent = Guid.Parse("11111111-1111-1111-1111-111111111112");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");

    [Fact]
    public async Task C01_C02_Ready_protects_until_thirty_minutes()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.True(roster.GetProtection(_eventId, _distanceId)!.Expired);
    }

    [Fact]
    public async Task C03_Paused_expires_after_thirty_minutes()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.PauseAsync(created.RunId);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal("Paused", book.SnapshotOf(created.RunId)!.Phase);
    }

    [Fact]
    public async Task C04_C09_C10_Finished_uncommitted_expires_without_commit_or_drop()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var finished = await Finish(book);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        var snapshot = book.SnapshotOf(finished.RunId)!;
        Assert.Equal("Finished", snapshot.Phase);
        Assert.Equal("Idle", snapshot.CommitState);
        Assert.True(snapshot.AutoDnsProtectionExpired);
        Assert.Empty(snapshot.CommittedRegistrationIds);
    }

    [Fact]
    public async Task C05_C06_Running_stays_protected_and_playback_does_not_age_the_clock()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.SetPlaybackAsync(created.RunId, 60);
        clock.Advance(TimeSpan.FromMinutes(45));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal("Running", book.SnapshotOf(created.RunId)!.Phase);
        Assert.Null(book.SnapshotOf(created.RunId)!.AutoDnsProtectionExpiresAtUtc);
    }

    [Fact]
    public async Task C07_C08_Snapshot_and_repeated_reads_do_not_extend_protection()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(20));
        _ = book.SnapshotOf(created.RunId);
        _ = roster.GetProtection(_eventId, _distanceId);
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task C11_New_run_after_timeout_uses_the_new_run_window()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        var next = await book.NewRunAsync(created.RunId, confirmDiscard: false, seed: 8, runnerCount: null);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal(next.RunId, roster.GetProtection(_eventId, _distanceId)!.RunId);
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task C12_Reset_starts_a_fresh_ready_window()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        var reset = await book.ResetAsync(created.RunId, false);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.NotEqual(created.RunId, reset.RunId);
        clock.Advance(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task Protection_is_scoped_to_event_distance_and_roster()
    {
        var (book, roster) = NewBook();
        await book.CreateAsync(_eventId, _distanceId, 1, 4);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _b));
        Assert.False(roster.IsProtected(_eventId, _otherDistance, _a));
        Assert.False(roster.IsProtected(_otherEvent, _distanceId, _a));
    }

    [Fact]
    public async Task Resume_restores_running_protection_after_pause_timeout()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.PauseAsync(created.RunId);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        await book.ResumeAsync(created.RunId);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task Old_timeout_does_not_clear_a_newer_run()
    {
        var clock = Clock();
        var (book, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(10));
        var next = await book.NewRunAsync(created.RunId, false, 3, null);
        clock.Advance(TimeSpan.FromMinutes(20));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal(next.RunId, roster.GetProtection(_eventId, _distanceId)!.RunId);
    }

    private async Task<SimulationSnapshotDto> Finish(SimulationSessionBook book)
    {
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(60);
        return book.SnapshotOf(created.RunId)!;
    }

    private (SimulationSessionBook Book, ActiveSimulationRoster Roster) NewBook(TimeProvider? clock = null)
    {
        var book = new SimulationSessionBook(new Fields(Field()), new Gateway(), new NoopSimulationBroadcaster(), new TestSimulationJournal(), clock);
        return (book, new ActiveSimulationRoster(book));
    }

    private SimulationField Field()
        => new()
        {
            EventId = _eventId,
            DistanceId = _distanceId,
            Title = "Demo",
            DistanceKm = 0.05,
            Polyline = [new SimulationCoursePoint(10, 106), new SimulationCoursePoint(10.1, 106.1)],
            Checkpoints =
            [
                new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                new SimulationCourseCheckpoint("finish", "Finish", 0.05, 10.1, 106.1, "finish")
            ],
            Eligible =
            [
                new SimulationAthleteSeed(_a, "A001", "An", "chip-a"),
                new SimulationAthleteSeed(_b, "A002", "Ba", "chip-b")
            ]
        };

    private static ManualTime Clock()
        => new(new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero));

    private sealed class Fields(SimulationField field) : ISimulationFieldSource
    {
        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(field);
    }

    private sealed class Gateway : ISimulationCommitGateway
    {
        public Task<SimulationCommitBatch> CommitAsync(SimulationCommitCommand command, CancellationToken cancellationToken = default)
            => Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList()));
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }
}
