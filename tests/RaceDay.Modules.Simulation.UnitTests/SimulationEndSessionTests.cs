using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationEndSessionTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private readonly Guid _owner = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

    [Fact]
    public async Task B01_End_ready_without_progress_succeeds()
    {
        var (book, _, _, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        var ended = await book.EndAsync(created.RunId, false);
        Assert.True(ended.Ended);
        Assert.False(ended.RequiresConfirmation);
        Assert.Null(book.SnapshotOf(created.RunId));
        Assert.Null((await book.PreviewAsync(_eventId, _distanceId)).ActiveRunId);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task B02_B17_End_running_without_confirm_keeps_session_and_protection()
    {
        var (book, _, broadcaster, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        var refused = await book.EndAsync(created.RunId, false);
        Assert.False(refused.Ended);
        Assert.True(refused.RequiresConfirmation);
        Assert.Equal(SimulationSessionBook.EndConfirmationMessage, refused.Message);
        Assert.Equal("Running", book.SnapshotOf(created.RunId)!.Phase);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Empty(broadcaster.Ended);
        Assert.Empty(broadcaster.Replaced);
    }

    [Fact]
    public async Task B03_End_running_with_confirm_succeeds()
    {
        var (book, _, broadcaster, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        var ended = await book.EndAsync(created.RunId, true);
        Assert.True(ended.Ended);
        Assert.Null(book.SnapshotOf(created.RunId));
        Assert.Single(broadcaster.Ended);
        Assert.Empty(broadcaster.Replaced);
        Assert.Equal(created.RunId, broadcaster.Ended[0].RunId);
        Assert.Equal(SimulationSessionBook.EndReasonOrganizer, broadcaster.Ended[0].Reason);
    }

    [Fact]
    public async Task B04_End_paused_requires_confirmation()
    {
        var (book, _, _, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.PauseAsync(created.RunId);
        var refused = await book.EndAsync(created.RunId, false);
        Assert.True(refused.RequiresConfirmation);
        Assert.Equal("Paused", book.SnapshotOf(created.RunId)!.Phase);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task B05_End_finished_uncommitted_requires_confirmation()
    {
        var (book, _, _, _) = NewBook();
        var finished = await Finish(book);
        var refused = await book.EndAsync(finished.RunId, false);
        Assert.True(refused.RequiresConfirmation);
        Assert.Equal("Finished", book.SnapshotOf(finished.RunId)!.Phase);
    }

    [Fact]
    public async Task B06_End_after_full_commit_succeeds_without_confirm()
    {
        var (book, _, _, _) = NewBook();
        var finished = await Finish(book);
        var committed = await book.CommitAsync(finished.RunId);
        Assert.True(committed.Accepted);
        Assert.Equal("Committed", committed.Snapshot.CommitState);
        var ended = await book.EndAsync(finished.RunId, false);
        Assert.True(ended.Ended);
    }

    [Fact]
    public async Task B07_Partial_commit_keeps_committed_ids_until_confirm_then_releases_slot()
    {
        var gatewayCommits = 0;
        var (book, _, _, roster) = NewBook(commit: command =>
        {
            gatewayCommits++;
            var first = command.Drafts[0];
            return Task.FromResult(new SimulationCommitBatch(true, null,
            [
                new SimulationCommitItemResult(first.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 12)
            ]));
        });
        var finished = await Finish(book);
        var partial = await book.CommitAsync(finished.RunId);
        Assert.Equal("Partial", partial.Snapshot.CommitState);
        var committedId = partial.Items.Single(item => item.Outcome == SimulationCommitOutcomes.CommittedThisRun).RegistrationId;
        var pendingId = committedId == _a ? _b : _a;
        Assert.False(roster.IsProtected(_eventId, _distanceId, committedId));
        Assert.True(roster.IsProtected(_eventId, _distanceId, pendingId));
        var refused = await book.EndAsync(finished.RunId, false);
        Assert.True(refused.RequiresConfirmation);
        Assert.Equal("Partial", book.SnapshotOf(finished.RunId)!.CommitState);
        var ended = await book.EndAsync(finished.RunId, true);
        Assert.True(ended.Ended);
        Assert.Equal(1, gatewayCommits);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task B08_B09_Only_the_event_organizer_can_authorize_end()
    {
        var authorizer = new SimulationAuthorizer(new FakeUser(_owner, admin: false), new FakeAccess(_owner));
        await authorizer.EnsureCanManageAsync(_eventId);

        var other = new SimulationAuthorizer(new FakeUser(Guid.NewGuid(), admin: false), new FakeAccess(_owner));
        var otherError = await Assert.ThrowsAsync<DomainException>(() => other.EnsureCanManageAsync(_eventId));
        Assert.Equal("Bạn không có quyền điều khiển giả lập của giải này.", otherError.Message);

        var runner = new SimulationAuthorizer(new FakeUser(Guid.NewGuid(), admin: false), new FakeAccess(_owner));
        await Assert.ThrowsAsync<DomainException>(() => runner.EnsureCanManageAsync(_eventId));

        var photographer = new SimulationAuthorizer(new FakeUser(Guid.NewGuid(), admin: true), new FakeAccess(_owner));
        await Assert.ThrowsAsync<DomainException>(() => photographer.EnsureCanManageAsync(_eventId));
    }

    [Fact]
    public async Task B10_End_of_old_run_id_does_not_close_the_replacement()
    {
        var (book, _, _, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        var reset = await book.ResetAsync(created.RunId, false);
        await Assert.ThrowsAsync<DomainException>(() => book.EndAsync(created.RunId, true));
        Assert.Equal(reset.RunId, book.SnapshotOf(reset.RunId)!.RunId);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task B11_Double_end_is_not_found_and_does_not_throw_unhandled()
    {
        var (book, _, broadcaster, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        Assert.True((await book.EndAsync(created.RunId, false)).Ended);
        var missing = await Assert.ThrowsAsync<DomainException>(() => book.EndAsync(created.RunId, false));
        Assert.Equal("Không tìm thấy lượt giả lập.", missing.Message);
        Assert.Single(broadcaster.Ended);
    }

    [Fact]
    public async Task B12_Create_after_end_reloads_the_roster()
    {
        var (book, fields, _, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.EndAsync(created.RunId, false);
        fields.Next = FieldWith(new SimulationAthleteSeed(_b, "A002", "Ba", "chip-b"));
        var again = await book.CreateAsync(_eventId, _distanceId, null, 9);
        Assert.NotEqual(created.RunId, again.RunId);
        Assert.Equal(_b, Assert.Single(again.Athletes).RegistrationId);
        Assert.Equal(9, again.Seed);
    }

    [Fact]
    public async Task B13_Commit_after_end_is_rejected()
    {
        var (book, _, _, _) = NewBook();
        var finished = await Finish(book);
        await book.EndAsync(finished.RunId, true);
        await Assert.ThrowsAsync<DomainException>(() => book.CommitAsync(finished.RunId));
    }

    [Fact]
    public async Task B14_B15_B16_End_releases_protection_without_writing_race_data()
    {
        var (book, _, _, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        await book.EndAsync(created.RunId, false);
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        Assert.Null(roster.GetProtection(_eventId, _distanceId));
        await Assert.ThrowsAsync<DomainException>(() => book.StartAsync(created.RunId));
    }

    [Fact]
    public async Task End_and_commit_do_not_overlap()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (book, _, _, _) = NewBook(commit: async command =>
        {
            started.SetResult();
            await release.Task;
            return new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 10)).ToList());
        });
        var finished = await Finish(book);
        var committing = book.CommitAsync(finished.RunId);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<SimulationBusyException>(() => book.EndAsync(finished.RunId, true));
        release.SetResult();
        var committed = await committing;
        Assert.True(committed.Accepted);
        Assert.Equal("Committed", book.SnapshotOf(finished.RunId)!.CommitState);
    }

    [Fact]
    public async Task Clock_tick_after_end_does_not_publish_a_new_snapshot()
    {
        var (book, _, broadcaster, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.EndAsync(created.RunId, true);
        var snapshots = broadcaster.Snapshots.Count;
        await book.AdvanceRunningAsync(1);
        Assert.Equal(snapshots, broadcaster.Snapshots.Count);
        Assert.Null(book.SnapshotOf(created.RunId));
    }

    [Fact]
    public async Task Broadcast_failure_does_not_restore_an_ended_session()
    {
        var (book, _, broadcaster, roster) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        broadcaster.FailEnded = true;
        var ended = await book.EndAsync(created.RunId, false);
        Assert.True(ended.Ended);
        Assert.Null(book.SnapshotOf(created.RunId));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task Snapshot_reads_do_not_extend_ready_protection()
    {
        var clock = new ManualTime(new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero));
        var (book, _, _, roster) = NewBook(clock);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(book.SnapshotOf(created.RunId)!.AutoDnsProtectionActive);
        }

        clock.Advance(TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59));
        Assert.True(roster.IsProtected(_eventId, _distanceId, _a));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(roster.IsProtected(_eventId, _distanceId, _a));
        var expired = book.SnapshotOf(created.RunId)!;
        Assert.True(expired.AutoDnsProtectionExpired);
        Assert.False(expired.AutoDnsProtectionActive);
        Assert.Equal("Ready", expired.Phase);
    }

    private async Task<SimulationSnapshotDto> Finish(
        SimulationSessionBook book,
        Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? handler = null)
    {
        _ = handler;
        var created = await book.CreateAsync(_eventId, _distanceId, null, 4);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(60);
        var finished = book.SnapshotOf(created.RunId);
        Assert.Equal("Finished", finished!.Phase);
        return finished;
    }

    private (SimulationSessionBook Book, MutableFields Fields, RecordingBroadcaster Broadcaster, ActiveSimulationRoster Roster) NewBook(
        TimeProvider? clock = null,
        Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? commit = null)
    {
        var fields = new MutableFields(ValidField());
        var gateway = new RecordingGateway { Handler = commit };
        var broadcaster = new RecordingBroadcaster();
        var book = new SimulationSessionBook(fields, gateway, broadcaster, new TestSimulationJournal(), clock);
        return (book, fields, broadcaster, new ActiveSimulationRoster(book));
    }

    private SimulationField ValidField()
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

    private SimulationField FieldWith(params SimulationAthleteSeed[] athletes)
    {
        var field = ValidField();
        return new SimulationField
        {
            EventId = field.EventId,
            DistanceId = field.DistanceId,
            Title = field.Title,
            DistanceKm = field.DistanceKm,
            CourseError = field.CourseError,
            Polyline = field.Polyline,
            Checkpoints = field.Checkpoints,
            Eligible = athletes
        };
    }

    private sealed class MutableFields(SimulationField next) : ISimulationFieldSource
    {
        public SimulationField Next { get; set; } = next;

        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(Next);
    }

    private sealed class RecordingGateway : ISimulationCommitGateway
    {
        public Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? Handler { get; set; }

        public Task<SimulationCommitBatch> CommitAsync(SimulationCommitCommand command, CancellationToken cancellationToken = default)
            => Handler is not null
                ? Handler(command)
                : Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                    new SimulationCommitItemResult(
                        draft.RegistrationId,
                        SimulationCommitOutcomes.CommittedThisRun,
                        null,
                        SimulationClockMath.RoundSeconds(draft.ElapsedSeconds))).ToList()));
    }

    private sealed class RecordingBroadcaster : ISimulationBroadcaster
    {
        public List<SimulationSnapshotDto> Snapshots { get; } = [];
        public List<SimulationRunReplacedDto> Replaced { get; } = [];
        public List<SimulationRunEndedDto> Ended { get; } = [];
        public bool FailEnded { get; set; }

        public Task PublishAsync(SimulationSnapshotDto snapshot, CancellationToken cancellationToken = default)
        {
            Snapshots.Add(snapshot);
            return Task.CompletedTask;
        }

        public Task PublishReplacedAsync(SimulationRunReplacedDto notice, CancellationToken cancellationToken = default)
        {
            Replaced.Add(notice);
            return Task.CompletedTask;
        }

        public Task PublishEndedAsync(SimulationRunEndedDto notice, CancellationToken cancellationToken = default)
        {
            if (FailEnded)
            {
                throw new InvalidOperationException("hub");
            }

            Ended.Add(notice);
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }

    private sealed class FakeUser(Guid id, bool admin) : ICurrentUserAccessor
    {
        public Guid? UserId => id;
        public bool IsInRole(string role) => admin && role == "Admin";
    }

    private sealed class FakeAccess(Guid ownerId) : IEventOrganizerAccessQuery
    {
        public Task<EventOrganizerAccessInfo?> GetAsync(Guid eventId, CancellationToken cancellationToken = default)
            => Task.FromResult<EventOrganizerAccessInfo?>(new(eventId, ownerId, "Draft", "Demo"));
    }
}
