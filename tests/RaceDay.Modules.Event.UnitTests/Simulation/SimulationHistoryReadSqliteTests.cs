using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Simulation;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public sealed class SimulationHistoryReadSqliteTests : IAsyncLifetime
{
    private SqliteConnection? _connection;
    private RaceEvent? _race;
    private EventDistance? _distance;
    private EventRegistration? _runner;
    private readonly Guid _actor = Guid.NewGuid();
    private readonly DateTime _start = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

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
            Guid.NewGuid(), "History Read", "Ha Noi", today, new GeoPoint(21.0, 105.8),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"), 50, startTime: new TimeOnly(7, 0));
        _distance = EventDistance.Create(_race.Id, "5K", 5, 50, 100_000, "#FC4C02", "5K", "{}",
        [
            ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
            ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
        ], startAt: new TimeOnly(7, 0));
        _race.ReplaceDistances([_distance]);
        _runner = EventRegistration.Create(
            _race.Id, _distance.Id, Guid.NewGuid(), "Runner BIB1", "bib1@test.vn",
            "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        _runner.MarkPaidPendingApproval();
        _runner.Confirm("BIB1");

        await using var db = Open();
        db.RaceEvents.Add(_race);
        db.Registrations.Add(_runner);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Lists_runs_results_checkpoints_and_pages_stably()
    {
        var runA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
        await CommitAsync(runA);
        await using var db = Open();
        var query = new EfSimulationHistoryReadQuery(db);

        var runs = await query.ListCommittedRunsAsync(_race!.Id, _distance!.Id, 1, 20);
        Assert.NotNull(runs);
        Assert.Equal(1, runs.TotalCount);
        Assert.Equal(runA, runs.Items.Single().RunId);

        var results = await query.ListRunResultsAsync(runA, 1, 20);
        Assert.NotNull(results);
        Assert.Equal(_runner!.Id, results.Items.Single().RegistrationId);
        Assert.Equal("BIB1", results.Items.Single().Bib);
        Assert.Equal(SimulationHistoryCompleteness.Complete, results.Items.Single().HistoryCompleteness);

        var history = await query.GetRunnerHistoryAsync(_race.Id, _distance.Id, _runner.Id, runA, 1, 20);
        Assert.NotNull(history);
        Assert.Equal(2, history.Runs.Single().Checkpoints.Count);
        Assert.Equal("CP-0", history.Runs.Single().Checkpoints[0].CheckpointExternalId);
        Assert.Equal("CP-0", history.Runs.Single().Checkpoints[0].CheckpointName);

        var detail = await query.GetRunnerCheckpointsAsync(runA, _runner.Id);
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Checkpoints.Count);
        Assert.Equal(1, detail.Checkpoints[1].Sequence);

        Assert.Null(await query.ListCommittedRunsAsync(Guid.NewGuid(), _distance.Id, 1, 20));
        Assert.Null(await query.GetRunnerHistoryAsync(Guid.NewGuid(), _distance.Id, _runner.Id, null, 1, 20));
    }

    [Fact]
    public async Task Legacy_official_result_without_history_is_unavailable()
    {
        await using (var db = Open())
        {
            var registration = await db.Registrations.SingleAsync();
            registration.SetLeaderboardResult(_start, _start.AddSeconds(25), 25);
            await db.SaveChangesAsync();
        }

        await using var read = Open();
        var page = await new EfSimulationHistoryReadQuery(read)
            .GetRunnerHistoryAsync(_race!.Id, _distance!.Id, _runner!.Id, null, 1, 20);
        Assert.NotNull(page);
        Assert.Empty(page.Runs);
        Assert.Equal(SimulationHistoryCompleteness.Unavailable, page.OfficialHistoryStatus);
        Assert.Equal(25, page.OfficialResultSeconds);
    }

    private async Task CommitAsync(Guid runId)
    {
        await using var db = Open();
        Assert.Equal(1, await Writer(db).CommitAsync(Request(runId), default));
    }

    private SimulationAtomicFinishRequest Request(Guid runId)
        => new(runId, _race!.Id, _distance!.Id, _runner!.Id, "BIB1", "Runner BIB1", 11, 5, 2, _actor,
            _start, _start.AddSeconds(30), 30, 30_000_000,
            [
                new SimulationSplitDraft("CP-0", 0, 0, "CP-0", "Start", 0, 0),
                new SimulationSplitDraft("CP-FIN", 30, 30_000_000, "CP-FIN", "Finish", 5, 1)
            ]);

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
