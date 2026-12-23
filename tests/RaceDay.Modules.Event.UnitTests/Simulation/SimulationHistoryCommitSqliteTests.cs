using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Simulation;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

/// <summary>
/// SQLite relational checks for History persistence. This does not prove PostgreSQL
/// filtered unique indexes or isolation. Those remain for a later opt-in phase.
/// </summary>
public sealed class SimulationHistoryCommitSqliteTests : IAsyncLifetime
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
            Guid.NewGuid(), "History Race", "Ha Noi", today, new GeoPoint(21.0, 105.8),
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
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task Valid_finish_writes_history_and_passages_together()
    {
        await using var db = Open();
        var writer = Writer(db);
        var written = await writer.CommitAsync(Request(), default);
        Assert.Equal(1, written);

        await using var read = Open();
        var registration = await read.Registrations.SingleAsync(row => row.Id == _runner!.Id);
        Assert.Equal(RegistrationStatus.Finished, registration.Status);
        Assert.Equal(1, await read.SimulationRunResults.CountAsync());
        Assert.Equal(2, await read.SimulationRunCheckpointHistories.CountAsync());
        Assert.Equal(2, await read.RegistrationCheckpointPassages.CountAsync());
        var history = await read.SimulationRunResults.SingleAsync();
        Assert.Equal(SimulationRunResultStatus.Active, history.Status);
        Assert.Equal("BIB1", history.BibNumber);
    }

    [Fact]
    public async Task Invalid_history_rolls_back_finish_and_passages()
    {
        await using var db = Open();
        var writer = Writer(db);
        var request = Request() with
        {
            Splits =
            [
                Split("CP-0", 0, 0, "Start", 0),
                Split("CP-0", 1, 10, "Finish", 5)
            ]
        };

        await Assert.ThrowsAnyAsync<Exception>(() => writer.CommitAsync(request, default));

        await using var read = Open();
        var registration = await read.Registrations.SingleAsync(row => row.Id == _runner!.Id);
        Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
        Assert.Null(registration.ResultSeconds);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
        Assert.Equal(0, await read.RegistrationCheckpointPassages.CountAsync());
    }

    [Fact]
    public async Task Existing_passage_is_kept_and_history_uses_current_run_time()
    {
        var startCheckpoint = _distance!.Checkpoints.Single(checkpoint => checkpoint.ExternalId == "CP-0");
        await using (var seed = Open())
        {
            seed.RegistrationCheckpointPassages.Add(
                RegistrationCheckpointPassage.Create(
                    _runner!.Id, _race!.Id, _distance.Id, startCheckpoint.Id, _start.AddMinutes(-30)));
            await seed.SaveChangesAsync();
        }

        await using var db = Open();
        Assert.Equal(1, await Writer(db).CommitAsync(Request(), default));

        await using var read = Open();
        var passage = await read.RegistrationCheckpointPassages.SingleAsync(
            row => row.CheckpointId == startCheckpoint.Id);
        Assert.Equal(_start.AddMinutes(-30), passage.PassedAtUtc);
        var historyStart = await read.SimulationRunCheckpointHistories.SingleAsync(
            row => row.CheckpointExternalId == "CP-0");
        Assert.Equal(_start, historyStart.PassedAtUtc);
    }

    [Fact]
    public async Task C01_Zero_row_finish_writes_no_history()
    {
        await using (var db = Open())
        {
            var registration = await db.Registrations.SingleAsync();
            registration.Finish(_start.AddSeconds(12), 12);
            await db.SaveChangesAsync();
        }

        await using (var db = Open())
        {
            Assert.Equal(0, await Writer(db).CommitAsync(Request(), default));
        }

        await using var read = Open();
        Assert.Equal(12, (await read.Registrations.SingleAsync()).ResultSeconds);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
        Assert.Equal(0, await read.SimulationRunCheckpointHistories.CountAsync());
    }

    [Fact]
    public async Task C06_SaveChanges_failure_rolls_back_finish_history_and_passages()
    {
        await using (var db = Open())
        {
            db.SavingChanges += (_, _) => throw new InvalidOperationException("save failed");
            await Assert.ThrowsAsync<InvalidOperationException>(() => Writer(db).CommitAsync(Request(), default));
            Assert.Empty(db.ChangeTracker.Entries());
        }

        await using var read = Open();
        Assert.Equal(RegistrationStatus.Confirmed, (await read.Registrations.SingleAsync()).Status);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
        Assert.Equal(0, await read.RegistrationCheckpointPassages.CountAsync());
    }

    [Fact]
    public async Task C05_Cancellation_after_start_does_not_leave_partial_history()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await using (var db = Open())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => Writer(db).CommitAsync(Request(), cancelled.Token));
            Assert.Empty(db.ChangeTracker.Entries());
        }

        await using var read = Open();
        Assert.Equal(RegistrationStatus.Confirmed, (await read.Registrations.SingleAsync()).Status);
        Assert.Equal(0, await read.SimulationRunResults.CountAsync());
    }

    [Fact]
    public async Task RF09_Partial_batch_keeps_successful_runners_and_isolates_failures()
    {
        var runners = new List<EventRegistration> { _runner! };
        await using (var seed = Open())
        {
            for (var i = 2; i <= 4; i++)
            {
                var runner = EventRegistration.Create(
                    _race!.Id, _distance!.Id, Guid.NewGuid(), "Runner BIB" + i, $"bib{i}@test.vn",
                    "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
                runner.MarkPaidPendingApproval();
                runner.Confirm("BIB" + i);
                seed.Registrations.Add(runner);
                runners.Add(runner);
            }

            await seed.SaveChangesAsync();
        }

        await using (var db = Open())
        {
            Assert.Equal(1, await Writer(db).CommitAsync(RequestFor(runners[0], "BIB1"), default));
        }

        await using (var db = Open())
        {
            var bad = RequestFor(runners[1], "BIB2") with
            {
                Splits = [Split("CP-0", 0, 0, "Start", 0), Split("CP-0", 1, 10, "Finish", 5)]
            };
            await Assert.ThrowsAnyAsync<Exception>(() => Writer(db).CommitAsync(bad, default));
            Assert.Empty(db.ChangeTracker.Entries());
        }

        await using (var db = Open())
        {
            db.SavingChanges += (_, _) => throw new InvalidOperationException("passage/history save failed");
            await Assert.ThrowsAnyAsync<InvalidOperationException>(
                () => Writer(db).CommitAsync(RequestFor(runners[2], "BIB3"), default));
            Assert.Empty(db.ChangeTracker.Entries());
        }

        await using (var db = Open())
        {
            Assert.Equal(1, await Writer(db).CommitAsync(RequestFor(runners[3], "BIB4"), default));
        }

        await using var read = Open();
        Assert.Equal(RegistrationStatus.Finished, (await read.Registrations.SingleAsync(row => row.Id == runners[0].Id)).Status);
        Assert.Equal(RegistrationStatus.Confirmed, (await read.Registrations.SingleAsync(row => row.Id == runners[1].Id)).Status);
        Assert.Equal(RegistrationStatus.Confirmed, (await read.Registrations.SingleAsync(row => row.Id == runners[2].Id)).Status);
        Assert.Equal(RegistrationStatus.Finished, (await read.Registrations.SingleAsync(row => row.Id == runners[3].Id)).Status);
        Assert.Equal(2, await read.SimulationRunResults.CountAsync());
        Assert.Equal(4, await read.SimulationRunCheckpointHistories.CountAsync());
        Assert.Equal(1, await read.SimulationRunResults.CountAsync(row => row.RegistrationId == runners[0].Id));
        Assert.Equal(0, await read.SimulationRunResults.CountAsync(row => row.RegistrationId == runners[1].Id));
        Assert.Equal(0, await read.SimulationRunResults.CountAsync(row => row.RegistrationId == runners[2].Id));
        Assert.Equal(1, await read.SimulationRunResults.CountAsync(row => row.RegistrationId == runners[3].Id));
    }

    [Fact]
    public async Task Delete_invalidates_active_history_without_removing_rows()
    {
        await using (var db = Open())
        {
            Assert.Equal(1, await Writer(db).CommitAsync(Request(), default));
        }

        await using (var db = Open())
        {
            var store = new EfSimulationHistoryStore(db);
            await store.InvalidateActiveAsync(_runner!.Id, _actor, SimulationRunResult.LeaderboardDeletedReason, default);
            var registration = await db.Registrations.SingleAsync(row => row.Id == _runner.Id);
            registration.RemoveLeaderboardResult();
            await db.SaveChangesAsync();
        }

        await using var read = Open();
        var history = await read.SimulationRunResults.SingleAsync();
        Assert.Equal(SimulationRunResultStatus.Invalidated, history.Status);
        Assert.Equal(2, await read.SimulationRunCheckpointHistories.CountAsync());
        Assert.Equal(RegistrationStatus.Confirmed, (await read.Registrations.SingleAsync()).Status);
    }

    private SimulationAtomicFinishRequest Request()
        => RequestFor(_runner!, "BIB1");

    private SimulationAtomicFinishRequest RequestFor(EventRegistration runner, string bib)
        => new(
            Guid.NewGuid(),
            _race!.Id,
            _distance!.Id,
            runner.Id,
            bib,
            runner.FullName,
            11,
            5,
            2,
            _actor,
            _start,
            _start.AddSeconds(30),
            30,
            30_000_000,
            [
                Split("CP-0", 0, 0, "Start", 0),
                Split("CP-FIN", 1, 30_000_000, "Finish", 5)
            ]);

    private static SimulationSplitDraft Split(
        string id, int sequence, long micros, string type, double km)
        => new(id, micros / 1_000_000d, micros, id, type, km, sequence);

    private EventDbContext Open()
        => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection!).Options);

    private static EfSimulationAtomicFinishWriter Writer(EventDbContext db)
        => new(db, new EnabledGate(), new NoStartScans(), new OpenPublication());

    private sealed class EnabledGate : ISimulationDemoGate
    {
        public bool Enabled => true;
        public string? StartTimeZone => "UTC";
    }

    private sealed class NoStartScans : IStartScanExistsQuery
    {
        public Task<IReadOnlySet<Guid>> FindRegistrationsWithScansAsync(
            IReadOnlyCollection<Guid> registrationIds,
            IReadOnlyCollection<Guid> checkpointIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    }

    private sealed class OpenPublication : ISimulationResultsPublicationQuery
    {
        public Task<string?> PublishedLockReasonAsync(
            Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }
}
