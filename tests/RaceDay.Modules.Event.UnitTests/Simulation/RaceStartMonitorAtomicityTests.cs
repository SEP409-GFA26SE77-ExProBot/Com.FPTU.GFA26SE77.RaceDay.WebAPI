using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Shared.Application.Time;
using System.Data.Common;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public class RaceStartMonitorAtomicityTests
{
    private static readonly Guid Organizer = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Staff = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task C01_Successful_auto_dns_writes_one_status_change_and_one_timeline()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.DNS, gun.RaceStatus);
        Assert.Equal(1, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(1, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
        var change = await fx.LastChangeAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, change.PreviousStatus);
        Assert.Equal(RaceStatus.DNS, change.Status);
        Assert.Equal(Guid.Empty, change.ChangedByUserId);
        Assert.Equal(EventRegistration.AutoDnsReason, change.Reason);
    }

    [Fact]
    public async Task C02_C04_C06_History_save_failure_rolls_back_dns_and_retry_succeeds_once()
    {
        var failHistory = true;
        await using var fx = await Fixture.CreateAsync(interceptor: new FailHistoryInterceptor(() => failHistory));
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(0, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));

        failHistory = false;
        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(1, await fx.CountChangesAsync(fx.GunOnly.Id));
        await fx.TickAsync();
        Assert.Equal(1, await fx.CountChangesAsync(fx.GunOnly.Id));
    }

    [Fact]
    public async Task C03_Cancellation_during_history_save_rolls_back()
    {
        using var cts = new CancellationTokenSource();
        await using var fx = await Fixture.CreateAsync(interceptor: new CancelHistoryInterceptor(cts));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fx.TickAsync(cts.Token));
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
    }

    [Fact]
    public async Task C05_Zero_row_update_writes_no_history()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.WriteChipAsync(fx.GunOnly.Id, fx.NowUtc.AddMinutes(-1));
        await fx.TickAsync();
        Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(0, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
    }

    [Fact]
    public async Task C07_Gun_start_survives_later_dns_failure()
    {
        await using var fx = await Fixture.CreateAsync(interceptor: new FailHistoryInterceptor(() => true));
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.NotNull(gun.StartedAtUtc);
        Assert.Null(gun.StartChipAtUtc);
    }

    [Fact]
    public async Task C08_One_runner_history_failure_does_not_corrupt_the_other_runner()
    {
        var failId = Guid.Empty;
        await using var fx = await Fixture.CreateAsync(interceptor: new FailHistoryForRegistrationInterceptor(() => failId));
        failId = fx.GunOnly.Id;
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.Outsider.Id)).RaceStatus);
        Assert.Equal(1, await fx.CountChangesAsync(fx.Outsider.Id));
    }

    [Fact]
    public async Task D01_Chip_written_during_dns_update_is_not_overwritten()
    {
        Fixture? fx = null;
        var interceptor = new DnsUpdateInterceptor(async () =>
        {
            await fx!.WriteChipOnIndependentConnectionAsync(fx.GunOnly.Id, fx.NowUtc.AddMinutes(-1));
        });
        await using (fx = await Fixture.CreateAsync(interceptor: interceptor, sharedCache: true))
        {
            interceptor.TargetId = fx.GunOnly.Id;
            await fx.PrepareGunStartAsync();
            await fx.TickAsync();
            Assert.True(interceptor.SawDnsUpdate);
            Assert.True(interceptor.Interleaved);
            var gun = await fx.ReloadAsync(fx.GunOnly.Id);
            Assert.Equal(RaceStatus.Running, gun.RaceStatus);
            Assert.NotNull(gun.StartChipAtUtc);
            Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        }
    }

    [Fact]
    public async Task D02_Finish_written_during_dns_update_is_not_overwritten()
    {
        Fixture? fx = null;
        var interceptor = new DnsUpdateInterceptor(async () =>
        {
            await fx!.WriteFinishOnIndependentConnectionAsync(fx.GunOnly.Id, fx.NowUtc.AddMinutes(-1));
        });
        await using (fx = await Fixture.CreateAsync(interceptor: interceptor, sharedCache: true))
        {
            interceptor.TargetId = fx.GunOnly.Id;
            await fx.PrepareGunStartAsync();
            await fx.TickAsync();
            Assert.True(interceptor.SawDnsUpdate);
            Assert.True(interceptor.Interleaved);
            var gun = await fx.ReloadAsync(fx.GunOnly.Id);
            Assert.Equal(RaceStatus.Finished, gun.RaceStatus);
            Assert.NotNull(gun.FinishedAtUtc);
            Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        }
    }

    [Fact]
    public async Task D03_Passage_written_after_batch_load_blocks_dns()
    {
        Fixture? fx = null;
        var interceptor = new DnsUpdateInterceptor(async () =>
        {
            await fx!.WritePassageOnIndependentConnectionAsync(fx.GunOnly.Id);
        });
        await using (fx = await Fixture.CreateAsync(interceptor: interceptor, sharedCache: true))
        {
            interceptor.TargetId = fx.GunOnly.Id;
            await fx.PrepareGunStartAsync();
            await fx.TickAsync();
            Assert.True(interceptor.SawDnsUpdate);
            Assert.True(interceptor.Interleaved);
            Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
            Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        }
    }

    [Fact]
    public async Task D04_Two_monitors_write_dns_history_once()
    {
        await using var fx = await Fixture.CreateAsync(sharedCache: true);
        await Task.WhenAll(fx.TickAsync(), fx.TickAsync());
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(1, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(1, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
    }

    [Fact]
    public async Task D05_Protection_checked_immediately_before_write_skips_dns()
    {
        await using var fx = await Fixture.CreateAsync();
        fx.Roster.ProtectAfterLookups = 1;
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id);
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
    }

    [Fact]
    public async Task D10_History_previous_status_matches_row_at_successful_update()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.TickAsync();
        var change = await fx.LastChangeAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, change.PreviousStatus);
    }

    [Fact]
    public async Task E07_No_chip_on_distance_skips_auto_dns()
    {
        await using var fx = await Fixture.CreateAsync(includeChipReader: false);
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _services;
        private readonly string? _shared;
        public RaceEvent Race { get; }
        public EventDistance Distance { get; }
        public EventRegistration GunOnly { get; }
        public EventRegistration Outsider { get; }
        public LateRoster Roster { get; }
        public DateTime NowUtc { get; }

        private Fixture(
            SqliteConnection connection,
            ServiceProvider services,
            RaceEvent race,
            EventDistance distance,
            EventRegistration gunOnly,
            EventRegistration outsider,
            LateRoster roster,
            DateTime nowUtc,
            string? shared)
        {
            _connection = connection;
            _services = services;
            Race = race;
            Distance = distance;
            GunOnly = gunOnly;
            Outsider = outsider;
            Roster = roster;
            NowUtc = nowUtc;
            _shared = shared;
        }

        public static async Task<Fixture> CreateAsync(
            IInterceptor? interceptor = null,
            bool sharedCache = false,
            bool includeChipReader = true)
        {
            var name = Guid.NewGuid().ToString("N");
            var cs = sharedCache ? $"Data Source=file:{name}?mode=memory&cache=shared" : "Data Source=:memory:";
            var connection = new SqliteConnection(cs);
            await connection.OpenAsync();
            await using (var setup = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options))
            {
                var script = setup.Database.GenerateCreateScript()
                    .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
                    .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
                    .Replace("{", "{{", StringComparison.Ordinal)
                    .Replace("}", "}}", StringComparison.Ordinal);
                await setup.Database.ExecuteSqlRawAsync(script);
            }

            var nowUtc = new DateTime(2026, 12, 22, 3, 10, 0, DateTimeKind.Utc);
            var today = RaceLocalTime.Today(nowUtc);
            var gunLocal = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc.AddMinutes(-10), RaceLocalTime.Zone));
            var race = OpenRace(today, gunLocal);
            var distance = race.Distances.Single();
            EventRegistration? chip = null;
            if (includeChipReader)
            {
                chip = Runner(race, distance, "C001");
                chip.RecordChipStart(nowUtc.AddMinutes(-9));
            }

            var gunOnly = Runner(race, distance, "G001");
            var outsider = Runner(race, distance, "O001");
            await using (var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options))
            {
                db.RaceEvents.Add(race);
                if (chip is not null) db.Registrations.Add(chip);
                db.Registrations.AddRange(gunOnly, outsider);
                await db.SaveChangesAsync();
            }

            var roster = new LateRoster();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Simulation:Enabled"] = "true"
            }).Build());
            services.AddDbContext<EventDbContext>(builder =>
            {
                if (sharedCache) builder.UseSqlite(cs);
                else builder.UseSqlite(connection);
                if (interceptor is not null) builder.AddInterceptors(interceptor);
            });
            services.AddSingleton<IActiveSimulationRoster>(roster);
            return new Fixture(connection, services.BuildServiceProvider(), race, distance, gunOnly, outsider, roster, nowUtc, cs);
        }

        public Task PrepareGunStartAsync()
        {
            var monitor = new RaceStartMonitor(
                _services.GetRequiredService<IServiceScopeFactory>(),
                new FixedClock(NowUtc.AddMinutes(-9)),
                NullLogger<RaceStartMonitor>.Instance);
            return monitor.TickAsync(NowUtc.AddMinutes(-9), CancellationToken.None);
        }

        public Task TickAsync(CancellationToken ct = default)
        {
            var monitor = new RaceStartMonitor(
                _services.GetRequiredService<IServiceScopeFactory>(),
                new FixedClock(NowUtc),
                NullLogger<RaceStartMonitor>.Instance);
            return monitor.TickAsync(NowUtc, ct);
        }

        public async Task<EventRegistration> ReloadAsync(Guid id)
        {
            await using var db = OpenDb();
            return await db.Registrations.AsNoTracking().SingleAsync(x => x.Id == id);
        }

        public async Task<int> CountChangesAsync(Guid id)
        {
            await using var db = OpenDb();
            return await db.RaceStatusChanges.CountAsync(x => x.RegistrationId == id && x.Status == RaceStatus.DNS);
        }

        public async Task<int> CountDnsTimelineAsync(Guid id)
        {
            await using var db = OpenDb();
            return await db.RegistrationTimeline.CountAsync(x => x.RegistrationId == id && x.Step == RegistrationTimelineSteps.Dns);
        }

        public async Task<RaceStatusChange> LastChangeAsync(Guid id)
        {
            await using var db = OpenDb();
            return await db.RaceStatusChanges.AsNoTracking().SingleAsync(x => x.RegistrationId == id && x.Status == RaceStatus.DNS);
        }

        public async Task WriteChipAsync(Guid id, DateTime atUtc)
        {
            await using var db = OpenDb();
            var reg = await db.Registrations.SingleAsync(x => x.Id == id);
            Assert.True(reg.RecordChipStart(atUtc));
            await db.SaveChangesAsync();
        }

        public async Task WriteChipOnIndependentConnectionAsync(Guid id, DateTime atUtc)
        {
            await using var lease = OpenIndependentDb();
            Assert.NotSame(_connection, lease.Connection);
            var reg = await lease.Db.Registrations.SingleAsync(x => x.Id == id);
            Assert.True(reg.RecordChipStart(atUtc));
            await lease.Db.SaveChangesAsync();
        }

        public async Task WriteFinishOnIndependentConnectionAsync(Guid id, DateTime atUtc)
        {
            await using var lease = OpenIndependentDb();
            Assert.NotSame(_connection, lease.Connection);
            var reg = await lease.Db.Registrations.SingleAsync(x => x.Id == id);
            Assert.True(reg.Finish(atUtc, 1200));
            await lease.Db.SaveChangesAsync();
        }

        public async Task WritePassageOnIndependentConnectionAsync(Guid id)
        {
            await using var lease = OpenIndependentDb();
            Assert.NotSame(_connection, lease.Connection);
            var checkpoint = Distance.Checkpoints.First();
            lease.Db.RegistrationCheckpointPassages.Add(RegistrationCheckpointPassage.Create(
                id, Race.Id, Distance.Id, checkpoint.Id, NowUtc.AddMinutes(-1)));
            await lease.Db.SaveChangesAsync();
        }

        public async Task SetRaceStatusOnIndependentConnectionAsync(Guid id, RaceStatus status)
        {
            await using var lease = OpenIndependentDb();
            Assert.NotSame(_connection, lease.Connection);
            await lease.Db.Registrations.Where(x => x.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RaceStatus, status));
        }

        private EventDbContext OpenDb()
            => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection).Options);

        private IndependentDb OpenIndependentDb()
        {
            var connection = new SqliteConnection((_shared ?? _connection.ConnectionString) + ";Default Timeout=2");
            connection.Open();
            var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options);
            return new IndependentDb(connection, db);
        }

        private sealed class IndependentDb(SqliteConnection connection, EventDbContext db) : IAsyncDisposable
        {
            public SqliteConnection Connection { get; } = connection;
            public EventDbContext Db { get; } = db;

            public async ValueTask DisposeAsync()
            {
                await Db.DisposeAsync();
                await Connection.DisposeAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            await _connection.DisposeAsync();
        }

        private static RaceEvent OpenRace(DateOnly eventDate, TimeOnly start)
        {
            var race = RaceEvent.CreateDraft(
                Organizer, "Auto DNS Race", "Ha Noi", eventDate, new GeoPoint(21.0, 105.8),
                OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"), 50, startTime: start);
            var distance = EventDistance.Create(race.Id, "5K", 5, 50, 100_000, "#FC4C02", "5K", "{}",
            [
                ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
                ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
            ], startAt: start);
            distance.SetBibConfig(null, 1, 50);
            race.ReplaceDistances([distance]);
            race.ReplaceDocuments(
            [
                EventDocument.Create(race.Id, "official-letter", "Official letter", "letter.pdf", "/files/letter.pdf", required: true),
                EventDocument.Create(race.Id, "security", "Security plan", "security.pdf", "/files/security.pdf", required: true),
                EventDocument.Create(race.Id, "plan", "Kế hoạch", "plan.pdf", "/files/plan.pdf", required: true),
                EventDocument.Create(race.Id, "rules", "Điều lệ", "rules.pdf", "/files/rules.pdf", required: true)
            ]);
            race.SubmitForApproval();
            race.Approve();
            race.OpenRegistration();
            return race;
        }

        private static EventRegistration Runner(RaceEvent race, EventDistance distance, string bib)
        {
            var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Runner " + bib, bib + "@test.vn",
                "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
            reg.MarkPaidPendingApproval();
            reg.Confirm(bib);
            reg.CheckIn(Staff, DateTime.UtcNow);
            reg.ConfirmKitCollected(Staff, DateTime.UtcNow);
            return reg;
        }
    }

    private sealed class LateRoster : IActiveSimulationRoster
    {
        private readonly HashSet<(Guid, Guid, Guid)> _ids = [];
        public int ProtectAfterLookups { get; set; }
        private int _lookups;

        public void Protect(Guid eventId, Guid distanceId, Guid registrationId)
            => _ids.Add((eventId, distanceId, registrationId));

        public bool IsProtected(Guid eventId, Guid distanceId, Guid registrationId)
        {
            _lookups++;
            if (ProtectAfterLookups > 0 && _lookups <= ProtectAfterLookups)
            {
                return false;
            }

            return _ids.Contains((eventId, distanceId, registrationId));
        }

        public ActiveSimulationProtection? GetProtection(Guid eventId, Guid distanceId) => null;
    }

    private sealed class FailHistoryForRegistrationInterceptor(Func<Guid> registrationId) : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            ThrowIfNeeded(eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfNeeded(eventData);
            return ValueTask.FromResult(result);
        }

        private void ThrowIfNeeded(DbContextEventData eventData)
        {
            if (eventData.Context!.ChangeTracker.Entries<RaceStatusChange>()
                .Any(entry => entry.Entity.RegistrationId == registrationId()))
            {
                throw new InvalidOperationException("history");
            }
        }
    }

    private sealed class FailHistoryInterceptor(Func<bool> shouldFail) : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            ThrowIfNeeded(eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfNeeded(eventData);
            return ValueTask.FromResult(result);
        }

        private void ThrowIfNeeded(DbContextEventData eventData)
        {
            if (shouldFail() && eventData.Context!.ChangeTracker.Entries<RaceStatusChange>().Any())
            {
                throw new InvalidOperationException("history");
            }
        }
    }

    private sealed class CancelHistoryInterceptor(CancellationTokenSource cts) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<RaceStatusChange>().Any())
            {
                cts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                cts.Token.ThrowIfCancellationRequested();
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class DnsUpdateInterceptor(Func<Task> beforeUpdate) : DbCommandInterceptor
    {
        public bool SawDnsUpdate { get; private set; }
        public bool Interleaved { get; private set; }
        public int Hits { get; private set; }
        public int LastRows { get; private set; } = -1;
        public Guid TargetId { get; set; }
        private int _passageHits;

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (IsAutoDnsUpdate(command.CommandText))
            {
                LastRows = result;
            }

            return ValueTask.FromResult(result);
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await MaybeInterleave(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await MaybeInterleave(command);
            return result;
        }

        internal static bool IsAutoDnsUpdate(string sql)
            => sql.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
               && sql.Contains("event_registrations", StringComparison.OrdinalIgnoreCase)
               && (sql.Contains(RaceStartMonitor.AutoDnsUpdateTag, StringComparison.Ordinal)
                   || (sql.Contains("StartChipAtUtc", StringComparison.OrdinalIgnoreCase)
                       && sql.Contains("checkpoint_passages", StringComparison.OrdinalIgnoreCase)));

        private async Task MaybeInterleave(DbCommand command)
        {
            var sql = command.CommandText;
            if (IsAutoDnsUpdate(sql))
            {
                SawDnsUpdate = true;
                Hits++;
            }

            if (!Interleaved
                && TargetId != Guid.Empty
                && sql.Contains("checkpoint_passages", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                && CommandHasId(command, TargetId))
            {
                _passageHits++;
                if (_passageHits >= 2)
                {
                    await beforeUpdate();
                    Interleaved = true;
                }
            }
        }

        private static bool CommandHasId(DbCommand command, Guid id)
        {
            foreach (DbParameter parameter in command.Parameters)
            {
                if (parameter.Value is Guid guid && guid == id) return true;
                if (parameter.Value is string text && Guid.TryParse(text, out var parsed) && parsed == id) return true;
            }

            return command.CommandText.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)
                   || command.CommandText.Contains(id.ToString("N"), StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }
}
