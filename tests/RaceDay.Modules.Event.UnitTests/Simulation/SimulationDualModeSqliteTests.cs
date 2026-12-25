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

public sealed class SimulationDualModeSqliteTests : IAsyncLifetime
{
    private SqliteConnection? _connection;
    private RaceEvent? _race;
    private EventDistance? _distance;
    private EventRegistration? _individual;
    private EventRegistration? _group;
    private EventRegistration? _finished;
    private readonly Guid _actor = Guid.NewGuid();
    private readonly DateTime _now = new(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc);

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

        var today = RaceLocalTime.Today(_now);
        _race = RaceEvent.CreateDraft(
            Guid.NewGuid(), "Dual Race", "Ha Noi", today, new GeoPoint(21.0, 105.8),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"), 50, startTime: new TimeOnly(7, 0));
        _distance = EventDistance.Create(_race.Id, "5K", 5, 50, 100_000, "#FC4C02", "5K", "{}",
        [
            ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
            ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
        ], startAt: new TimeOnly(7, 0));
        _race.ReplaceDistances([_distance]);

        _individual = Runner("An", "BIB1");
        _individual.CheckIn(_actor, _now);
        _group = Runner("Ba", "BIB2");
        _group.RequireTicketClaim("ba@test.vn");
        _group.ClaimTicket(Guid.NewGuid(), _now);
        _finished = Runner("Chi", "BIB3");
        _finished.CheckIn(_actor, _now);
        Assert.True(_finished.Finish(_now.AddMinutes(30), 1800));

        await using var db = Open();
        db.RaceEvents.Add(_race);
        db.Registrations.AddRange(_individual, _group, _finished);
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
    public async Task Displayed_list_includes_official_result_and_uses_ticket_presence()
    {
        await using var db = Open();
        var query = Query(db);
        var displayed = await query.ListDisplayedAsync(_race!.Id, _distance!.Id);
        Assert.Equal(3, displayed.Count);
        Assert.True(displayed.Single(row => row.RegistrationId == _individual!.Id).IsCheckedIn);
        Assert.False(displayed.Single(row => row.RegistrationId == _group!.Id).IsCheckedIn);
        var finished = displayed.Single(row => row.RegistrationId == _finished!.Id);
        Assert.False(finished.Eligible);
        Assert.True(finished.ResultSeconds is not null);

        var eligible = await query.ListEligibleAsync(_race.Id, _distance.Id);
        Assert.DoesNotContain(eligible, row => row.RegistrationId == _finished.Id);
        Assert.Contains(eligible, row => row.RegistrationId == _individual.Id);
        Assert.Contains(eligible, row => row.RegistrationId == _group.Id);
    }

    [Fact]
    public async Task Group_presence_counts_as_check_in_and_kit_alone_does_not()
    {
        await using (var db = Open())
        {
            var group = await db.Registrations.SingleAsync(row => row.Id == _group!.Id);
            Assert.True(group.ConfirmPresence(_actor, _now));
            await db.SaveChangesAsync();
        }

        await using var read = Open();
        var attendance = await Query(read).ListAttendanceAsync([_group!.Id, _individual!.Id]);
        Assert.True(attendance.Single(row => row.RegistrationId == _group.Id).IsCheckedIn);
        Assert.True(attendance.Single(row => row.RegistrationId == _individual.Id).IsCheckedIn);
        Assert.Null((await read.Registrations.SingleAsync(row => row.Id == _group.Id)).KitCollectedAtUtc);
    }

    [Fact]
    public async Task Automatic_dns_skips_when_runner_checked_in_after_start_and_retry_does_not_duplicate()
    {
        await using var db = Open();
        var writer = Writer(db);
        var runId = Guid.NewGuid();
        var first = await writer.WriteAsync(_race!.Id, _distance!.Id, DnsDraft(_group!, runId), default);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, first.Outcome);

        await using (var check = Open())
        {
            Assert.Equal(RaceStatus.DNS, (await check.Registrations.SingleAsync(row => row.Id == _group!.Id)).RaceStatus);
            Assert.Equal(1, await check.RaceStatusChanges.CountAsync(row => row.RegistrationId == _group.Id));
            Assert.Equal(0, await check.SimulationRunResults.CountAsync());
            Assert.Equal(0, await check.RegistrationCheckpointPassages.CountAsync());
            var stored = await check.Registrations.SingleAsync(row => row.Id == _group.Id);
            Assert.Null(stored.StartedAtUtc);
            Assert.Null(stored.StartChipAtUtc);
            Assert.Null(stored.FinishedAtUtc);
        }

        await using var retryDb = Open();
        var retry = await Writer(retryDb).WriteAsync(_race.Id, _distance.Id, DnsDraft(_group!, runId), default);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, retry.Outcome);
        Assert.Equal(1, await retryDb.RaceStatusChanges.CountAsync(row => row.RegistrationId == _group.Id));

        await using (var late = Open())
        {
            var runner = await late.Registrations.SingleAsync(row => row.Id == _individual!.Id);
            Assert.NotNull(runner.CheckedInAtUtc);
        }

        await using var skipDb = Open();
        var skipped = await Writer(skipDb).WriteAsync(_race.Id, _distance.Id, DnsDraft(_individual!, Guid.NewGuid()), default);
        Assert.Equal(SimulationCommitOutcomes.Skipped, skipped.Outcome);
        Assert.Equal(EfSimulationStatusWriter.LateCheckInSkipReason, skipped.Reason);
        Assert.Equal(RaceStatus.NotStarted, (await skipDb.Registrations.SingleAsync(row => row.Id == _individual!.Id)).RaceStatus);
        Assert.NotNull((await skipDb.Registrations.SingleAsync(row => row.Id == _individual.Id)).CheckedInAtUtc);
    }

    [Fact]
    public async Task Published_leaderboard_blocks_automatic_dns()
    {
        await using (var db = Open())
        {
            var distance = await db.Distances.SingleAsync(row => row.Id == _distance!.Id);
            distance.PublishResults(_now);
            await db.SaveChangesAsync();
        }

        await using var write = Open();
        var writer = new EfSimulationStatusWriter(write, new EnabledGate(), new SimulationResultsPublicationQuery(write), new NoStartScans());
        var result = await writer.WriteAsync(_race!.Id, _distance!.Id, DnsDraft(_group!, Guid.NewGuid()), default);
        Assert.Equal(SimulationCommitOutcomes.Skipped, result.Outcome);
        Assert.Equal(RaceStatus.NotStarted, (await write.Registrations.SingleAsync(row => row.Id == _group!.Id)).RaceStatus);
    }

    private SimulationFinishDraft DnsDraft(EventRegistration runner, Guid runId)
        => new(runner.Id, 0, runner.BibNumber!, [],
            new SimulationStatusDraft(runId, "DNS", "CheckInOnly", _actor, "CP-0", _now, AutomaticCheckInDns: true),
            runner.FullName);

    private EventRegistration Runner(string name, string bib)
    {
        var registration = EventRegistration.Create(
            _race!.Id, _distance!.Id, Guid.NewGuid(), name, $"{bib}@test.vn",
            "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        registration.MarkPaidPendingApproval();
        registration.Confirm(bib);
        return registration;
    }

    private EventDbContext Open()
        => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection!).Options);

    private static SimulationCandidateQuery Query(EventDbContext db) => new(db, new NoStartScans());

    private static EfSimulationStatusWriter Writer(EventDbContext db)
        => new(db, new EnabledGate(), new OpenPublication(), new NoStartScans());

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
