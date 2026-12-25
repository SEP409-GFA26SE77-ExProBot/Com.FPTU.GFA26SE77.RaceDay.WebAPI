using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationConcurrencyTest
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceA = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _distanceB = Guid.Parse("22222222-2222-2222-2222-222222222223");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private readonly Guid _c = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");

    [Fact]
    public async Task A04_Paused_timeout_resume_refused_when_runner_has_new_chip()
        => await AssertResumeRefused(FieldWith(_distanceA, Seed(_b, "A002", "Ba")));

    [Fact]
    public async Task A05_Paused_timeout_resume_refused_when_runner_missing_after_start_scan()
        => await AssertResumeRefused(FieldWith(_distanceA, Seed(_b, "A002", "Ba")));

    [Fact]
    public async Task A06_Paused_timeout_resume_refused_when_runner_finished()
        => await AssertResumeRefused(FieldWith(_distanceA, Seed(_b, "A002", "Ba")));

    [Fact]
    public async Task A07_Paused_timeout_resume_refused_when_runner_cancelled()
        => await AssertResumeRefused(FieldWith(_distanceA, Seed(_b, "A002", "Ba")));

    [Fact]
    public async Task A07B_Paused_timeout_resume_refused_when_only_bib_changed()
    {
        var clock = Clock();
        var fields = new MutableFields(Field(_distanceA));
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceA, null, 4);
        await book.StartAsync(created.RunId);
        await book.PauseAsync(created.RunId);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = FieldWith(_distanceA, Seed(_a, "CHANGED", "An"), Seed(_b, "A002", "Ba"));
        var error = await Assert.ThrowsAsync<DomainException>(() => book.ResumeAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.RosterNoLongerEligibleMessage, error.Message);
        Assert.Equal("Paused", book.SnapshotOf(created.RunId)!.Phase);
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
        Assert.Equal(2, book.SnapshotOf(created.RunId)!.Athletes.Count);
    }

    [Fact]
    public async Task B05_Result_removal_does_not_restore_old_session_protection()
    {
        var (book, roster) = NewBook(new MutableFields(Field(_distanceA)));
        var finished = await Finish(book, _distanceA);
        await book.CommitAsync(finished.RunId);
        var registration = EventRegistration.Create(_eventId, _distanceA, Guid.NewGuid(), "An", "an@test.vn",
            "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        registration.MarkPaidPendingApproval();
        registration.Confirm("A001");
        registration.Start(DateTime.UtcNow);
        registration.Finish(DateTime.UtcNow.AddMinutes(20), 1200);
        registration.RemoveLeaderboardResult();
        Assert.Equal(RaceStatus.Running, registration.RaceStatus);
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
        Assert.Contains(_a, book.SnapshotOf(finished.RunId)!.CommittedRegistrationIds);
        var retry = await book.CommitAsync(finished.RunId);
        Assert.Equal("Committed", retry.Snapshot.CommitState);
    }

    [Fact]
    public async Task B08_Commit_cancellation_releases_hold_and_lock()
    {
        var clock = Clock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource();
        var (book, roster) = NewBook(new MutableFields(Field(_distanceA)), clock, async (_, ct) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new SimulationCommitBatch(true, null, []);
        });
        var finished = await Finish(book, _distanceA);
        var committing = book.CommitAsync(finished.RunId, cts.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        clock.Advance(TimeSpan.FromMinutes(30));
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => committing);
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
        var snapshot = book.SnapshotOf(finished.RunId)!;
        Assert.NotEqual("Committing", snapshot.CommitState);
        var ended = await book.EndAsync(finished.RunId, true).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(ended.Ended);
    }

    [Fact]
    public async Task B11_Commit_after_protection_expired_does_not_restore_protection()
    {
        var clock = Clock();
        var (book, roster) = NewBook(new MutableFields(Field(_distanceA)), clock);
        var finished = await Finish(book, _distanceA);
        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
        var committed = await book.CommitAsync(finished.RunId);
        Assert.True(committed.Accepted);
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
        Assert.False(committed.Snapshot.AutoDnsProtectionActive);
    }

    [Fact]
    public async Task R04_Revalidation_on_distance_a_does_not_disturb_distance_b()
    {
        var clock = Clock();
        var fields = new MutableFields(Field(_distanceA));
        var (book, roster) = NewBook(fields, clock);
        var runA = await book.CreateAsync(_eventId, _distanceA, null, 4);
        fields.Next = Field(_distanceB, Seed(_c, "C001", "Chi"));
        var runB = await book.CreateAsync(_eventId, _distanceB, null, 5);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = Field(_distanceA);
        var started = await book.StartAsync(runA.RunId);
        Assert.Equal("Running", started.Phase);
        Assert.True(roster.IsProtected(_eventId, _distanceA, _a));
        Assert.Equal(runB.RunId, book.SnapshotOf(runB.RunId)!.RunId);
        Assert.False(roster.IsProtected(_eventId, _distanceB, _c));
        var endedB = await book.EndAsync(runB.RunId, false);
        Assert.True(endedB.Ended);
        Assert.True(roster.IsProtected(_eventId, _distanceA, _a));
    }

    [Fact]
    public async Task R04_Concurrent_revalidation_and_other_distance_session_do_not_deadlock()
    {
        var clock = Clock();
        var fields = new DistanceFields();
        fields.Set(Field(_distanceA));
        var (book, roster) = NewBook(fields, clock);
        var runA = await book.CreateAsync(_eventId, _distanceA, null, 4);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Set(Field(_distanceB, Seed(_c, "C001", "Chi")));
        var startA = book.StartAsync(runA.RunId);
        var createB = book.CreateAsync(_eventId, _distanceB, null, 5);
        await Task.WhenAll(startA, createB).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(roster.IsProtected(_eventId, _distanceA, _a));
        var runB = await createB;
        Assert.NotNull(book.SnapshotOf(runB.RunId));
        await book.EndAsync(runB.RunId, false).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(roster.IsProtected(_eventId, _distanceA, _a));
    }

    [Fact]
    public async Task R05_Protection_snapshot_uses_one_clock_read_for_the_whole_roster()
    {
        var clock = new CountingTime(new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero));
        var (book, roster) = NewBook(new MutableFields(Field(_distanceA)), clock);
        await book.CreateAsync(_eventId, _distanceA, null, 4);
        clock.Reads = 0;
        var snapshot = roster.GetProtection(_eventId, _distanceA)!;
        Assert.True(snapshot.Active);
        Assert.Equal(2, snapshot.RegistrationIds.Count);
        Assert.Equal(1, clock.Reads);
        clock.Advance(TimeSpan.FromMinutes(30));
        clock.Reads = 0;
        var expired = roster.GetProtection(_eventId, _distanceA)!;
        Assert.False(expired.Active);
        Assert.True(expired.Expired);
        Assert.Empty(expired.RegistrationIds);
        Assert.Equal(1, clock.Reads);
    }

    private async Task AssertResumeRefused(SimulationField next)
    {
        var clock = Clock();
        var fields = new MutableFields(Field(_distanceA));
        var (book, roster) = NewBook(fields, clock);
        var created = await book.CreateAsync(_eventId, _distanceA, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(0.2);
        await book.PauseAsync(created.RunId);
        clock.Advance(TimeSpan.FromMinutes(30));
        fields.Next = next;
        var error = await Assert.ThrowsAsync<DomainException>(() => book.ResumeAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.RosterNoLongerEligibleMessage, error.Message);
        Assert.Equal("Paused", book.SnapshotOf(created.RunId)!.Phase);
        Assert.False(roster.IsProtected(_eventId, _distanceA, _a));
    }

    private async Task<SimulationSnapshotDto> Finish(SimulationSessionBook book, Guid distanceId)
    {
        var created = await book.CreateAsync(_eventId, distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(60);
        return book.SnapshotOf(created.RunId)!;
    }

    private (SimulationSessionBook Book, ActiveSimulationRoster Roster) NewBook(
        ISimulationFieldSource fields,
        TimeProvider? clock = null,
        Func<SimulationCommitCommand, CancellationToken, Task<SimulationCommitBatch>>? commit = null)
    {
        var book = new SimulationSessionBook(fields, new Gateway(commit), new NoopSimulationBroadcaster(), new TestSimulationJournal(), clock);
        return (book, new ActiveSimulationRoster(book));
    }

    private SimulationField Field(Guid distanceId, params SimulationAthleteSeed[] athletes)
        => FieldWith(distanceId, athletes.Length == 0 ? [Seed(_a, "A001", "An"), Seed(_b, "A002", "Ba")] : athletes);

    private SimulationAthleteSeed Seed(Guid id, string bib, string name) => new(id, bib, name, "chip-" + bib);

    private SimulationField FieldWith(Guid distanceId, params SimulationAthleteSeed[] athletes)
        => new()
        {
            EventId = _eventId,
            DistanceId = distanceId,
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
        public SimulationField Next { get; set; } = next;
        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(Next.DistanceId == distanceId ? Next : FieldCopy(Next, distanceId));

        private static SimulationField FieldCopy(SimulationField field, Guid distanceId)
            => new()
            {
                EventId = field.EventId,
                DistanceId = distanceId,
                Title = field.Title,
                DistanceKm = field.DistanceKm,
                Polyline = field.Polyline,
                Checkpoints = field.Checkpoints,
                Eligible = field.Eligible
            };
    }

    private sealed class DistanceFields : ISimulationFieldSource
    {
        private readonly Dictionary<Guid, SimulationField> _fields = [];
        public void Set(SimulationField field) => _fields[field.DistanceId] = field;
        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(_fields[distanceId]);
    }

    private sealed class Gateway(Func<SimulationCommitCommand, CancellationToken, Task<SimulationCommitBatch>>? handler) : ISimulationCommitGateway
    {
        public Task<SimulationCommitBatch> CommitAsync(SimulationCommitCommand command, CancellationToken cancellationToken = default)
            => handler is not null
                ? handler(command, cancellationToken)
                : Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                    new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList()));
    }

    private class ManualTime(DateTimeOffset now) : TimeProvider
    {
        protected DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public void Advance(TimeSpan delta) => Now += delta;
    }

    private sealed class CountingTime(DateTimeOffset now) : ManualTime(now)
    {
        public int Reads { get; set; }
        public override DateTimeOffset GetUtcNow()
        {
            Reads++;
            return Now;
        }
    }
}
