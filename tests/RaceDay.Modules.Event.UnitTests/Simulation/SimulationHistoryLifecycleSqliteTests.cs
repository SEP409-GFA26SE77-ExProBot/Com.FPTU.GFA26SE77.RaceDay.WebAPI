using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Modules.Event.Infrastructure.Simulation;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public sealed class SimulationHistoryLifecycleSqliteTests : IAsyncLifetime
{
    private SqliteConnection? _connection;
    private RaceEvent? _race;
    private EventDistance? _distance;
    private EventRegistration? _runner;
    private readonly Guid _organizer = Guid.NewGuid();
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
            _organizer, "History Race", "Ha Noi", today, new GeoPoint(21.0, 105.8),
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
    public async Task E01_Delete_after_commit_invalidates_history_and_keeps_details()
    {
        await CommitAsync(Guid.NewGuid());
        await DeleteAsync();
        await using var read = Open();
        Assert.Null((await read.Registrations.SingleAsync()).ResultSeconds);
        var history = await read.SimulationRunResults.SingleAsync();
        Assert.Equal(SimulationRunResultStatus.Invalidated, history.Status);
        Assert.Equal(2, await read.SimulationRunCheckpointHistories.CountAsync());
    }

    [Fact]
    public async Task E02_Manual_override_supersedes_active_history()
    {
        await CommitAsync(Guid.NewGuid());
        await UpdateAsync("00:00:40");
        await using var read = Open();
        Assert.Equal(40, (await read.Registrations.SingleAsync()).ResultSeconds);
        Assert.Equal(SimulationRunResultStatus.Superseded, (await read.SimulationRunResults.SingleAsync()).Status);
    }

    [Fact]
    public async Task E03_Rfid_finish_noop_keeps_history_active()
    {
        await CommitAsync(Guid.NewGuid());
        await using (var db = Open())
        {
            var recorder = new RegistrationChipFinishRecorder(db, new EfSimulationHistoryStore(db));
            Assert.False(await recorder.RecordAsync(_runner!.Id, _race!.Id, _start, _start.AddSeconds(12)));
        }

        await using var read = Open();
        Assert.Equal(SimulationRunResultStatus.Active, (await read.SimulationRunResults.SingleAsync()).Status);
        Assert.Equal(30, (await read.Registrations.SingleAsync()).ResultSeconds);
    }

    [Fact]
    public async Task E04_E05_Delete_then_commit_b_keeps_a_invalidated_and_failed_b_writes_nothing()
    {
        var runA = Guid.NewGuid();
        await CommitAsync(runA);
        await DeleteAsync();

        await using (var db = Open())
        {
            var failed = Request(Guid.NewGuid()) with
            {
                Splits =
                [
                    Split("CP-0", 0, 0, "Start", 0),
                    Split("CP-0", 1, 10, "Finish", 5)
                ]
            };
            await Assert.ThrowsAnyAsync<Exception>(() => Writer(db).CommitAsync(failed, default));
        }

        await using (var readFail = Open())
        {
            Assert.Equal(1, await readFail.SimulationRunResults.CountAsync());
            Assert.Equal(SimulationRunResultStatus.Invalidated, (await readFail.SimulationRunResults.SingleAsync()).Status);
            Assert.Null((await readFail.Registrations.SingleAsync()).ResultSeconds);
        }

        var runB = Guid.NewGuid();
        await CommitAsync(runB);
        await using var read = Open();
        var rows = await read.SimulationRunResults.OrderBy(row => row.CommittedAtUtc).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(SimulationRunResultStatus.Invalidated, rows.Single(row => row.RunId == runA).Status);
        Assert.Equal(SimulationRunResultStatus.Active, rows.Single(row => row.RunId == runB).Status);

        await using var readHistory = Open();
        var query = new EfSimulationHistoryReadQuery(readHistory);
        var page = await query.GetRunnerHistoryAsync(_race!.Id, _distance!.Id, _runner!.Id, null, 1, 20);
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(runB, page.Runs[0].RunId);
        Assert.Equal("Active", page.Runs[0].Status);
        Assert.Equal("Invalidated", page.Runs[1].Status);
        Assert.Equal(2, page.Runs[0].Checkpoints.Count);
    }

    [Fact]
    public async Task E08_E09_Flag_independent_lifecycle_and_legacy_registration()
    {
        await using (var db = Open())
        {
            var registration = await db.Registrations.SingleAsync();
            registration.SetLeaderboardResult(_start, _start.AddSeconds(25), 25);
            await db.SaveChangesAsync();
        }

        await DeleteAsync();
        await using var read = Open();
        Assert.Null((await read.Registrations.SingleAsync()).ResultSeconds);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
    }

    [Fact]
    public async Task E10_Simulation_does_not_overwrite_foreign_official_result()
    {
        await using (var db = Open())
        {
            var registration = await db.Registrations.SingleAsync();
            registration.Finish(_start.AddSeconds(18), 18);
            await db.SaveChangesAsync();
        }

        await using (var db = Open())
        {
            Assert.Equal(0, await Writer(db).CommitAsync(Request(Guid.NewGuid()), default));
        }

        await using var read = Open();
        Assert.Equal(18, (await read.Registrations.SingleAsync()).ResultSeconds);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
    }

    [Fact]
    public async Task E11_E13_Failed_or_published_manual_update_leaves_history_active()
    {
        await CommitAsync(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => UpdateAsync("bad"));
        await using (var read = Open())
        {
            Assert.Equal(SimulationRunResultStatus.Active, (await read.SimulationRunResults.SingleAsync()).Status);
        }

        await using (var db = Open())
        {
            var distance = await db.Distances.SingleAsync();
            distance.PublishResults(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<DomainException>(() => UpdateAsync("00:00:40"));
        await using var after = Open();
        Assert.Equal(SimulationRunResultStatus.Active, (await after.SimulationRunResults.SingleAsync()).Status);
        Assert.Equal(30, (await after.Registrations.SingleAsync()).ResultSeconds);
    }

    [Fact]
    public async Task E12_Delete_save_failure_rolls_back_result_and_history()
    {
        await CommitAsync(Guid.NewGuid());
        await using (var db = Open())
        {
            db.SavingChanges += (_, _) => throw new InvalidOperationException("save failed");
            await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(db));
        }

        await using var read = Open();
        Assert.Equal(30, (await read.Registrations.SingleAsync()).ResultSeconds);
        Assert.Equal(SimulationRunResultStatus.Active, (await read.SimulationRunResults.SingleAsync()).Status);
    }

    private async Task CommitAsync(Guid runId)
    {
        await using var db = Open();
        Assert.Equal(1, await Writer(db).CommitAsync(Request(runId), default));
    }

    private async Task DeleteAsync()
    {
        await using var db = Open();
        await DeleteAsync(db);
    }

    private async Task DeleteAsync(EventDbContext db)
    {
        var user = User();
        await new DeleteLeaderboardResultCommandHandler(
            new RaceEventRepository(db),
            new EventRegistrationRepository(db),
            user,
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

    private SimulationAtomicFinishRequest Request(Guid runId)
        => new(runId, _race!.Id, _distance!.Id, _runner!.Id, "BIB1", "Runner BIB1", 11, 5, 2, _actor,
            _start, _start.AddSeconds(30), 30, 30_000_000,
            [Split("CP-0", 0, 0, "Start", 0), Split("CP-FIN", 1, 30_000_000, "Finish", 5)]);

    private static SimulationSplitDraft Split(string id, int sequence, long micros, string type, double km)
        => new(id, micros / 1_000_000d, micros, id, type, km, sequence);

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
