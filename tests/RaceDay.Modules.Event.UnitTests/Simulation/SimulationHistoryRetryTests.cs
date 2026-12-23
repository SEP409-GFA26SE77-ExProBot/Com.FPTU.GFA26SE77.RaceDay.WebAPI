using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public sealed class SimulationHistoryRetryTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _registrationId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _runA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private readonly Guid _runB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
    private readonly DateTime _start = new(2026, 11, 7, 6, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task D01_D02_Retry_same_run_with_matching_active_history_is_idempotent()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Active, 91, _start);
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, item.Outcome);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D03_D09_Retry_after_invalidated_does_not_restore()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Invalidated, 91, _start);
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Skipped, item.Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryInvalidatedReason, item.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D04_D10_Retry_after_superseded_does_not_overwrite()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Superseded, 91, _start);
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.AlreadyRecordedElsewhere, item.Outcome);
        Assert.Equal(SimulationResultCommitter.HistorySupersededReason, item.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D05_D06_Different_run_is_not_owned_by_same_seed_or_seconds()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Active, 91, _start);
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runB))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.AlreadyRecordedElsewhere, item.Outcome);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D08_Cached_commit_without_history_is_unknown()
    {
        var writer = new FakeAtomic();
        var item = (await Committer(writer, new MemoryHistory(), Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Unknown, item.Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryMissingReason, item.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D11_Active_history_that_does_not_match_official_is_unknown()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Active, 40, _start.AddSeconds(40));
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Unknown, item.Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryConflictReason, item.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D12_Empty_run_id_does_not_write()
    {
        var writer = new FakeAtomic();
        var item = (await Committer(writer, new MemoryHistory(), Eligible()).CommitAsync(Command(Guid.Empty))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Skipped, item.Outcome);
        Assert.Equal(SimulationResultCommitter.MissingRunIdReason, item.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D13_History_lookup_failure_is_retryable()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory { Error = new InvalidOperationException("history down") };
        var item = (await Committer(writer, history, Eligible()).CommitAsync(Command(_runA))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Retryable, item.Outcome);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task D16_Dns_retry_does_not_require_finish_history()
    {
        var writer = new FakeAtomic();
        var status = new FakeStatus();
        var command = new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [new SimulationFinishDraft(
                _registrationId, 10, "A0042",
                Decision: new SimulationStatusDraft(_runA, "DNS", "Không xuất phát", Guid.NewGuid(), "cp", _start))],
            [_registrationId],
            RunId: _runA,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2);
        var item = (await Committer(writer, new MemoryHistory(), Eligible(), status).CommitAsync(command)).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, item.Outcome);
        Assert.Equal(1, status.Calls);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Retry_after_unknown_with_matching_history_recovers_without_write()
    {
        var writer = new FakeAtomic();
        var history = new MemoryHistory();
        history.Seed(_runA, _registrationId, SimulationRunResultStatus.Active, 91, _start);
        var item = (await Committer(writer, history, Finished()).CommitAsync(Command(_runA, unresolved: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, item.Outcome);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Retry_after_unknown_cached_missing_history_does_not_write()
    {
        var writer = new FakeAtomic();
        var first = (await Committer(writer, new MemoryHistory(), Finished()).CommitAsync(Command(_runA, cached: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Unknown, first.Outcome);
        var retry = (await Committer(writer, new MemoryHistory(), Finished()).CommitAsync(Command(_runA, unresolved: true))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.Unknown, retry.Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryMissingReason, retry.Reason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Legacy_official_result_without_history_stays_already_recorded()
    {
        var writer = new FakeAtomic();
        var item = (await Committer(writer, new MemoryHistory(), Finished()).CommitAsync(Command(_runA))).Items.Single();
        Assert.Equal(SimulationCommitOutcomes.AlreadyRecordedElsewhere, item.Outcome);
        Assert.Equal(0, writer.Calls);
    }

    private SimulationResultCommitter Committer(
        FakeAtomic writer,
        MemoryHistory history,
        SimulationRegistrationState row,
        ISimulationStatusWriter? status = null)
        => new(
            new Gate(),
            new Start(_start),
            new Query(row),
            writer,
            history,
            new User(),
            new Access(),
            NullLogger<SimulationResultCommitter>.Instance,
            new Publication(),
            status);

    private SimulationCommitCommand Command(Guid runId, bool cached = false, bool unresolved = false)
        => new(
            _eventId,
            _distanceId,
            [new SimulationFinishDraft(_registrationId, 91, "A0042", RunnerName: "An", FinishSimMicroseconds: 91_000_000)],
            cached ? [_registrationId] : [],
            unresolved ? [_registrationId] : null,
            RunId: runId,
            Seed: 7,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2);

    private SimulationRegistrationState Eligible()
        => new(_registrationId, _eventId, _distanceId, "A0042", "An", "Confirmed", "NotStarted", null, null, null);

    private SimulationRegistrationState Finished()
        => new(_registrationId, _eventId, _distanceId, "A0042", "An", "Finished", "Finished", _start, _start, 91);

    private sealed class FakeAtomic : ISimulationAtomicFinishWriter
    {
        public int Calls { get; private set; }
        public Task<int> CommitAsync(SimulationAtomicFinishRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(1);
        }
    }

    private sealed class MemoryHistory : ISimulationHistoryLookup
    {
        private readonly Dictionary<(Guid, Guid), SimulationHistorySnapshot> _rows = [];
        public Exception? Error { get; set; }
        public void Seed(Guid runId, Guid registrationId, SimulationRunResultStatus status, long seconds, DateTime finished)
            => _rows[(runId, registrationId)] = new(Guid.NewGuid(), runId, registrationId, status, seconds, finished);
        public Task<SimulationHistorySnapshot?> FindAsync(Guid runId, Guid registrationId, CancellationToken cancellationToken = default)
        {
            if (Error is not null) throw Error;
            _rows.TryGetValue((runId, registrationId), out var row);
            return Task.FromResult(row);
        }
        public Task<SimulationHistorySnapshot?> FindActiveAsync(Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult(_rows.Values.FirstOrDefault(row => row.RegistrationId == registrationId && row.Status == SimulationRunResultStatus.Active));
    }

    private sealed class FakeStatus : ISimulationStatusWriter
    {
        public int Calls { get; private set; }
        public Task<SimulationCommitItemResult> WriteAsync(Guid eventId, Guid distanceId, SimulationFinishDraft draft, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, null));
        }
    }

    private sealed class Gate : ISimulationDemoGate { public bool Enabled => true; public string? StartTimeZone => "UTC"; }
    private sealed class Start(DateTime start) : ISimulationOfficialStartSource
    {
        public Task<OfficialStartClocks?> GetClocksAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<OfficialStartClocks?>(new(DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), null));
    }
    private sealed class Query(SimulationRegistrationState row) : ISimulationCandidateQuery
    {
        public Task<IReadOnlyList<SimulationRegistrationState>> ListEligibleAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<SimulationRegistrationState>>([]);
        public Task<SimulationRegistrationState?> GetAsync(Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult<SimulationRegistrationState?>(row);
    }
    private sealed class User : ICurrentUserAccessor { public Guid? UserId => Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1"); public bool IsInRole(string role) => false; }
    private sealed class Access : IEventSosOpsAccessQuery { public Task<bool> CanManageSosAsync(Guid eventId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(true); }
    private sealed class Publication : ISimulationResultsPublicationQuery { public Task<string?> PublishedLockReasonAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null); }
}
