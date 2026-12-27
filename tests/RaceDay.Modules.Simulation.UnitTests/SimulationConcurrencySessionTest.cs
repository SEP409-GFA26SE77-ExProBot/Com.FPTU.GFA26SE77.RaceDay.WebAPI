using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationConcurrencySessionTest
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private readonly Guid _c = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");

    [Fact]
    public async Task A01_Start_before_ready_timeout_does_not_need_revalidation()
    {
        var fields = new MutableFields(Field());
        var (book, roster) = NewBook(fields);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        fields.Loads = 0;
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Running", started.Phase);
        Assert.Equal(0, fields.Loads);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A02_A15_Ready_timeout_with_valid_roster_can_start()
    {
        var clock = Clock();
        var (book, roster) = NewBook(new MutableFields(Field()), clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Running", started.Phase);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A03_Ready_timeout_refuses_start_when_runner_was_dns()
    {
        var clock = Clock();
        var fields = new MutableFields(Field());
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = FieldWith(Seed(_b, "A002", "Ba"));
        var error = await Assert.ThrowsAsync<DomainException>(() => book.StartAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.RosterNoLongerEligibleMessage, error.Message);
        Assert.Equal("Ready", book.SnapshotOf(created.RunId)!.Phase);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal(2, book.SnapshotOf(created.RunId)!.Athletes.Count);
    }

    [Fact]
    public async Task A04_A05_A06_A07_Paused_timeout_refuses_resume_when_roster_lost_eligibility()
    {
        var clock = Clock();
        var fields = new MutableFields(Field());
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(0.2);
        await book.PauseAsync(created.RunId);
        var pausedSeconds = book.SnapshotOf(created.RunId)!.SimulatedSeconds;
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = FieldWith(Seed(_b, "CHANGED", "Ba"));
        var error = await Assert.ThrowsAsync<DomainException>(() => book.ResumeAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.RosterNoLongerEligibleMessage, error.Message);
        var snapshot = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Paused", snapshot.Phase);
        Assert.Equal(pausedSeconds, snapshot.SimulatedSeconds);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A08_Paused_timeout_resume_keeps_progress_when_roster_still_eligible()
    {
        var clock = Clock();
        var (book, roster) = NewBook(new MutableFields(Field()), clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(0.2);
        await book.PauseAsync(created.RunId);
        var pausedSeconds = book.SnapshotOf(created.RunId)!.SimulatedSeconds;
        clock.Advance(TimeSpan.FromMinutes(30));
        var resumed = await book.ResumeAsync(created.RunId);
        Assert.Equal("Running", resumed.Phase);
        Assert.Equal(pausedSeconds, resumed.SimulatedSeconds);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A09_Revalidation_failure_keeps_draft_and_does_not_restore_protection()
    {
        var clock = Clock();
        var fields = new MutableFields(Field());
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        fields.Fail = true;
        clock.Advance(TimeSpan.FromMinutes(30));
        var error = await Assert.ThrowsAsync<DomainException>(() => book.StartAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.RosterRevalidationFailedMessage, error.Message);
        Assert.Equal("Ready", book.SnapshotOf(created.RunId)!.Phase);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A10_Revalidation_does_not_add_new_runners()
    {
        var clock = Clock();
        var fields = new MutableFields(Field());
        var (book, _) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = FieldWith(Seed(_a, "A001", "An"), Seed(_b, "A002", "Ba"), Seed(_c, "A003", "Chi"));
        var started = await book.StartAsync(created.RunId);
        Assert.Equal(2, started.Athletes.Count);
        Assert.DoesNotContain(started.Athletes, athlete => athlete.RegistrationId == _c);
        Assert.Equal(4, started.Seed);
    }

    [Fact]
    public async Task A11_A12_A13_End_or_reset_during_revalidation_does_not_apply_stale_result()
    {
        var clock = Clock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fields = new MutableFields(Field())
        {
            BeforeLoad = async () =>
            {
                entered.TrySetResult();
                await release.Task;
            }
        };
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Arm();
        var starting = book.StartAsync(created.RunId);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<SimulationBusyException>(() => book.EndAsync(created.RunId, true));
        await Assert.ThrowsAsync<SimulationBusyException>(() => book.ResetAsync(created.RunId, false));
        release.SetResult();
        var started = await starting;
        Assert.Equal("Running", started.Phase);
        Assert.Equal(created.RunId, started.RunId);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task A14_Reset_after_timeout_revalidates_and_keeps_seed()
    {
        var clock = Clock();
        var fields = new MutableFields(Field());
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = FieldWith(Seed(_b, "A002", "Ba"));
        var error = await Assert.ThrowsAsync<DomainException>(() => book.ResetAsync(created.RunId, false));
        Assert.Equal(SimulationSessionBook.RosterNoLongerEligibleMessage, error.Message);
        Assert.Equal(created.RunId, book.SnapshotOf(created.RunId)!.RunId);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));

        fields.Next = Field();
        var reset = await book.ResetAsync(created.RunId, false);
        Assert.Equal(42, reset.Seed);
        Assert.Equal(2, reset.Athletes.Count);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task B01_B02_Finished_protects_until_full_commit()
    {
        var (book, roster) = NewBook(new MutableFields(Field()));
        var finished = await Finish(book);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.True(book.SnapshotOf(finished.RunId)!.AutoDnsProtectionActive);
        var committed = await book.CommitAsync(finished.RunId);
        Assert.Equal("Committed", committed.Snapshot.CommitState);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _b));
        Assert.False(committed.Snapshot.AutoDnsProtectionActive);
        Assert.False(committed.Snapshot.AutoDnsProtectionExpired);
        Assert.NotNull(book.SnapshotOf(finished.RunId));
    }

    [Fact]
    public async Task B03_B04_B10_Partial_commit_protects_only_uncommitted_runner()
    {
        var (book, roster) = NewBook(new MutableFields(Field()), commit: command =>
        {
            var first = command.Drafts[0];
            return Task.FromResult(new SimulationCommitBatch(true, null,
            [
                new SimulationCommitItemResult(first.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 12)
            ]));
        });
        var finished = await Finish(book);
        var partial = await book.CommitAsync(finished.RunId);
        var committedId = partial.Items.Single(item => item.Outcome == SimulationCommitOutcomes.CommittedThisRun).RegistrationId;
        var pendingId = committedId == _a ? _b : _a;
        Assert.False(roster.IsProtected(_eventId, _distanceId, committedId));
        Assert.True(roster.IsProtected(_eventId, _distanceId, pendingId));
        var protection = roster.GetProtection(_eventId, _distanceId)!;
        Assert.True(protection.Active);
        Assert.Contains(pendingId, protection.RegistrationIds);
        Assert.DoesNotContain(committedId, protection.RegistrationIds);
        Assert.True(partial.Snapshot.AutoDnsProtectionActive);

        var retry = await book.CommitAsync(finished.RunId);
        Assert.False(roster.IsProtected(_eventId, _distanceId, committedId));
        Assert.Contains(committedId, retry.Snapshot.CommittedRegistrationIds);
    }

    [Fact]
    public async Task B05_Committed_runner_is_not_protected_again_by_the_same_session()
    {
        var (book, roster) = NewBook(new MutableFields(Field()));
        var finished = await Finish(book);
        await book.CommitAsync(finished.RunId);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal("Finished", book.SnapshotOf(finished.RunId)!.Phase);
    }

    [Fact]
    public async Task B06_B07_B08_Commit_hold_survives_timeout_and_clears_after_failure_or_cancel()
    {
        var clock = Clock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fail = false;
        var (book, roster) = NewBook(new MutableFields(Field()), clock, async command =>
        {
            entered.TrySetResult();
            await release.Task;
            if (fail) throw new InvalidOperationException("commit");
            return new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList());
        });
        var finished = await Finish(book);
        var committing = book.CommitAsync(finished.RunId);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        fail = true;
        release.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => committing);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Equal("Finished", book.SnapshotOf(finished.RunId)!.Phase);
        Assert.Empty(book.SnapshotOf(finished.RunId)!.CommittedRegistrationIds);
    }

    [Fact]
    public async Task B09_End_during_commit_still_returns_busy()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (book, _) = NewBook(new MutableFields(Field()), commit: async command =>
        {
            entered.TrySetResult();
            await release.Task;
            return new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList());
        });
        var finished = await Finish(book);
        var committing = book.CommitAsync(finished.RunId);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<SimulationBusyException>(() => book.EndAsync(finished.RunId, true));
        release.SetResult();
        Assert.True((await committing).Accepted);
    }

    private async Task<SimulationSnapshotDto> Finish(SimulationSessionBook book)
    {
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(60);
        return book.SnapshotOf(created.RunId)!;
    }

    private (SimulationSessionBook Book, ActiveSimulationRoster Roster) NewBook(
        MutableFields fields,
        TimeProvider? clock = null,
        Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? commit = null)
    {
        var book = new SimulationSessionBook(fields, new Gateway(commit), new NoopSimulationBroadcaster(), new TestSimulationJournal(), clock);
        return (book, new ActiveSimulationRoster(book));
    }

    private SimulationField Field() => FieldWith(Seed(_a, "A001", "An"), Seed(_b, "A002", "Ba"));

    private SimulationAthleteSeed Seed(Guid id, string bib, string name) => new(id, bib, name, "chip-" + bib);

    private SimulationField FieldWith(params SimulationAthleteSeed[] athletes)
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
            Eligible = athletes
        };

    private static ManualTime Clock() => new(new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero));

    private sealed class MutableFields(SimulationField next) : ISimulationFieldSource
    {
        private bool _armed;
        public SimulationField Next { get; set; } = next;
        public int Loads { get; set; }
        public bool Fail { get; set; }
        public Func<Task>? BeforeLoad { get; set; }

        public void Arm() => _armed = true;

        public async Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
        {
            Loads++;
            if (_armed && BeforeLoad is not null) await BeforeLoad();
            if (Fail) throw new InvalidOperationException("db");
            return Next;
        }
    }

    private sealed class Gateway(Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? handler) : ISimulationCommitGateway
    {
        public Task<SimulationCommitBatch> CommitAsync(SimulationCommitCommand command, CancellationToken cancellationToken = default)
            => handler is not null
                ? handler(command)
                : Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                    new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList()));
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }
}
