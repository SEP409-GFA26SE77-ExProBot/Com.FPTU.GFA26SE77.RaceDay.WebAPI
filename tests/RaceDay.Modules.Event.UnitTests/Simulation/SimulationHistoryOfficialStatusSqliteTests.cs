using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Modules.Event.Infrastructure.Simulation;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public sealed class SimulationHistoryOfficialStatusSqliteTests : IAsyncLifetime
{
    private SqliteConnection? _connection;
    private RaceEvent? _race;
    private EventDistance? _distance;
    private EventDistance? _otherDistance;
    private EventRegistration? _runner;
    private EventRegistration? _otherRunner;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _actor = Guid.NewGuid();
    private readonly DateTime _start = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
    private readonly Guid _runA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _runB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");

    public async Task InitializeAsync()
    {
        var cs = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
        _connection = new SqliteConnection(cs);
        await _connection.OpenAsync();
        await using var setup = Open();
        var script = setup.Database.GenerateCreateScript()
            .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
            .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
            .Replace("{", "{{", StringComparison.Ordinal)
            .Replace("}", "}}", StringComparison.Ordinal);
        await setup.Database.ExecuteSqlRawAsync(script);

        var today = RaceLocalTime.Today(_start);
        _race = RaceEvent.CreateDraft(
            _organizer, "Official History", "Ha Noi", today, new GeoPoint(21.0, 105.8),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"), 50, startTime: new TimeOnly(7, 0));
        _distance = Distance(_race.Id, "5K");
        _otherDistance = Distance(_race.Id, "10K");
        _race.ReplaceDistances([_distance, _otherDistance]);
        _runner = Runner(_distance.Id, "Runner BIB1", "BIB1", "bib1@test.vn");
        _otherRunner = Runner(_otherDistance.Id, "Runner BIB2", "BIB2", "bib2@test.vn");

        await using var db = Open();
        db.RaceEvents.Add(_race);
        db.Registrations.AddRange(_runner, _otherRunner);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Case01_Active_history_on_first_page_keeps_official_complete()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync(page: 1, pageSize: 20);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("Active", page.Runs[0].Status);
        Assert.Equal(40, page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case02_Active_history_missing_from_current_page_keeps_official_complete()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync(page: 2, pageSize: 1);
        Assert.Single(page.Runs);
        Assert.Equal(_runA, page.Runs[0].RunId);
        Assert.Equal("Invalidated", page.Runs[0].Status);
        Assert.Equal(40, page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case03_Filter_by_invalidated_run_keeps_official_complete()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync(runId: _runA);
        Assert.Single(page.Runs);
        Assert.Equal("Invalidated", page.Runs[0].Status);
        Assert.Equal(40, page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case04_Filter_by_active_run_keeps_official_complete()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync(runId: _runB);
        Assert.Single(page.Runs);
        Assert.Equal("Active", page.Runs[0].Status);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case05_Page_beyond_history_keeps_official_complete()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync(page: 3, pageSize: 1);
        Assert.Empty(page.Runs);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(40, page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case06_Registration_without_official_result_is_unavailable()
    {
        var page = await HistoryAsync();
        Assert.Empty(page.Runs);
        Assert.Null(page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Unavailable, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case07_Manual_official_result_does_not_use_superseded_history()
    {
        await CommitAsync(_runner!, _distance!, _runA, 30, 11);
        await UpdateAsync("00:00:40");
        var page = await HistoryAsync();
        Assert.Equal("Superseded", page.Runs.Single().Status);
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.Runs.Single().HistoryCompleteness);
        Assert.Equal(40, page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Unavailable, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case08_Superseded_history_filter_does_not_change_official_status()
    {
        await CommitAsync(_runner!, _distance!, _runA, 30, 11);
        await UpdateAsync("00:00:40");
        var page = await HistoryAsync(runId: _runA);
        Assert.Equal("Superseded", page.Runs.Single().Status);
        Assert.Equal(SimulationHistoryCompleteness.Unavailable, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case09_Invalidated_history_without_official_result_is_unavailable()
    {
        await CommitAsync(_runner!, _distance!, _runA, 30, 11);
        await DeleteAsync();
        var page = await HistoryAsync();
        Assert.Equal("Invalidated", page.Runs.Single().Status);
        Assert.Equal("leaderboard-deleted", page.Runs.Single().InvalidationReason);
        Assert.Null(page.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Unavailable, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case10_Official_history_missing_checkpoint_is_incomplete()
    {
        await CommitAsync(_runner!, _distance!, _runA, 30, 11, splits: 1);
        var page = await HistoryAsync();
        Assert.Equal(SimulationHistoryCompleteness.Incomplete, page.Runs.Single().HistoryCompleteness);
        Assert.Equal(1, page.Runs.Single().RecordedCheckpointCount);
        Assert.Equal(SimulationHistoryCompleteness.Incomplete, page.OfficialHistoryStatus);
    }

    [Fact]
    public async Task Case11_Multiple_simulation_runs_keep_per_row_completeness()
    {
        await SeedTwoRunsAsync();
        var page = await HistoryAsync();
        Assert.Equal(2, page.Runs.Count);
        Assert.All(page.Runs, run => Assert.Equal(SimulationHistoryCompleteness.Complete, run.HistoryCompleteness));
        Assert.Equal(SimulationHistoryCompleteness.Complete, page.OfficialHistoryStatus);
        Assert.Equal(_runB, page.Runs[0].RunId);
        Assert.Equal(_runA, page.Runs[1].RunId);
    }

    [Fact]
    public async Task Case12_Event_distance_and_registration_isolation()
    {
        await SeedTwoRunsAsync();
        await CommitAsync(_otherRunner!, _otherDistance!, Guid.NewGuid(), 55, 7);

        await using var db = Open();
        var query = new EfSimulationHistoryReadQuery(db);
        Assert.Null(await query.GetRunnerHistoryAsync(Guid.NewGuid(), _distance!.Id, _runner!.Id, null, 1, 20));
        Assert.Null(await query.GetRunnerHistoryAsync(_race!.Id, _otherDistance!.Id, _runner.Id, null, 1, 20));
        Assert.Null(await query.GetRunnerHistoryAsync(_race.Id, _distance.Id, Guid.NewGuid(), null, 1, 20));

        var other = await query.GetRunnerHistoryAsync(_race.Id, _otherDistance.Id, _otherRunner!.Id, null, 1, 20);
        Assert.NotNull(other);
        Assert.Equal(55, other.OfficialResultSeconds);
        Assert.Equal(SimulationHistoryCompleteness.Complete, other.OfficialHistoryStatus);
        Assert.DoesNotContain(other.Runs, run => run.RunId == _runA || run.RunId == _runB);

        var original = await query.GetRunnerHistoryAsync(_race.Id, _distance.Id, _runner.Id, _runA, 1, 1);
        Assert.NotNull(original);
        Assert.Equal(SimulationHistoryCompleteness.Complete, original.OfficialHistoryStatus);
        Assert.Equal(_runA, original.Runs.Single().RunId);
    }

    private async Task SeedTwoRunsAsync()
    {
        await CommitAsync(_runner!, _distance!, _runA, 30, 42);
        await StampCommittedAtAsync(_runA, _start.AddMinutes(1));
        await DeleteAsync();
        await CommitAsync(_runner!, _distance!, _runB, 40, 99);
        await StampCommittedAtAsync(_runB, _start.AddMinutes(2));
    }

    private async Task<SimulationRunnerHistoryPage> HistoryAsync(Guid? runId = null, int page = 1, int pageSize = 20)
    {
        await using var db = Open();
        var result = await new EfSimulationHistoryReadQuery(db)
            .GetRunnerHistoryAsync(_race!.Id, _distance!.Id, _runner!.Id, runId, page, pageSize);
        Assert.NotNull(result);
        return result;
    }

    private async Task CommitAsync(
        EventRegistration runner,
        EventDistance distance,
        Guid runId,
        long seconds,
        int seed,
        int splits = 2)
    {
        await using var db = Open();
        Assert.Equal(1, await Writer(db).CommitAsync(Request(runner, distance, runId, seconds, seed, splits), default));
    }

    private async Task StampCommittedAtAsync(Guid runId, DateTime committedAtUtc)
    {
        await using var db = Open();
        await db.SimulationRunResults
            .Where(row => row.RunId == runId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.CommittedAtUtc, committedAtUtc));
    }

    private async Task DeleteAsync()
    {
        await using var db = Open();
        await new DeleteLeaderboardResultCommandHandler(
            new RaceEventRepository(db),
            new EventRegistrationRepository(db),
            User(),
            new EventUnitOfWork(db),
            Substitute.For<IEventBus>(),
            new EfSimulationHistoryStore(db),
            new EfSimulationHistoryStore(db))
            .Handle(new DeleteLeaderboardResultCommand(_race!.Id, _distance!.Id, _runner!.UserId), default);
    }

    private async Task UpdateAsync(string totalTime)
    {
        await using var db = Open();
        var start = new DateTimeOffset(_start, TimeSpan.Zero);
        var finish = totalTime == "00:00:40" ? start.AddSeconds(40) : start.AddSeconds(30);
        await new UpdateLeaderboardResultCommandHandler(
            new RaceEventRepository(db),
            new EventRegistrationRepository(db),
            User(),
            new EventUnitOfWork(db),
            Substitute.For<IEventBus>(),
            new EfSimulationHistoryStore(db),
            new EfSimulationHistoryStore(db))
            .Handle(new UpdateLeaderboardResultCommand(_race!.Id, _distance!.Id, _runner!.UserId, totalTime, start, finish), default);
    }

    private ICurrentUserAccessor User()
    {
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(_organizer);
        user.IsAdmin.Returns(false);
        return user;
    }

    private SimulationAtomicFinishRequest Request(
        EventRegistration runner,
        EventDistance distance,
        Guid runId,
        long seconds,
        int seed,
        int splits)
    {
        var drafts = new List<SimulationSplitDraft>
        {
            new("CP-0", 0, 0, "CP-0", "Start", 0, 0)
        };
        if (splits > 1)
        {
            drafts.Add(new("CP-FIN", seconds, seconds * 1_000_000, "CP-FIN", "Finish", 5, 1));
        }

        return new(runId, _race!.Id, distance.Id, runner.Id, runner.BibNumber!, runner.FullName, seed, 5, 2, _actor,
            _start, _start.AddSeconds(seconds), seconds, seconds * 1_000_000, drafts);
    }

    private EventRegistration Runner(Guid distanceId, string name, string bib, string email)
    {
        var registration = EventRegistration.Create(
            _race!.Id, distanceId, Guid.NewGuid(), name, email,
            "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        registration.MarkPaidPendingApproval();
        registration.Confirm(bib);
        return registration;
    }

    private static EventDistance Distance(Guid eventId, string name)
        => EventDistance.Create(eventId, name, 5, 50, 100_000, "#FC4C02", name, "{}",
        [
            ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
            ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
        ], startAt: new TimeOnly(7, 0));

    private EventDbContext Open()
        => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection!).Options);

    private static EfSimulationAtomicFinishWriter Writer(EventDbContext db)
        => new(db, new EnabledGate(), new NoStartScans(), new OpenPublication());

    private sealed class EnabledGate : ISimulationDemoGate { public bool Enabled => true; public string? StartTimeZone => "UTC"; }
    private sealed class NoStartScans : IStartScanExistsQuery
    {
        public Task<IReadOnlySet<Guid>> FindRegistrationsWithScansAsync(
            IReadOnlyCollection<Guid> registrationIds, IReadOnlyCollection<Guid> checkpointIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    }
    private sealed class OpenPublication : ISimulationResultsPublicationQuery
    {
        public Task<string?> PublishedLockReasonAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }
}
