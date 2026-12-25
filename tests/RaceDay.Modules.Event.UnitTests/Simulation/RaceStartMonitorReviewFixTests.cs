using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Application.Time;
using System.Data.Common;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public class RaceStartMonitorReviewFixTests
{
    private static readonly Guid Organizer = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Staff = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task R01_D10_NotStarted_to_Running_between_read_and_update_does_not_write_wrong_history()
    {
        Fixture? fx = null;
        var interceptor = new AutoDnsInterceptor(async () =>
        {
            await fx!.SetRaceStatusIndependentAsync(fx.NoKit.Id, RaceStatus.Running);
        });
        await using (fx = await Fixture.CreateAsync(interceptor))
        {
            interceptor.TargetId = fx.NoKit.Id;
            await fx.TickAsync();
            Assert.True(interceptor.SawTaggedUpdate);
            Assert.True(interceptor.Interleaved);
            Assert.Contains(0, interceptor.Rows);
            var row = await fx.ReloadAsync(fx.NoKit.Id);
            Assert.Equal(RaceStatus.Running, row.RaceStatus);
            Assert.Equal(0, await fx.CountChangesAsync(fx.NoKit.Id));
            Assert.Equal(0, await fx.CountDnsTimelineAsync(fx.NoKit.Id));
            Assert.DoesNotContain(fx.Audit.Actions, action => action.Action == EventAudit.RunnerAutoDns && action.ResourceId == fx.NoKit.Id.ToString());
            Assert.DoesNotContain(fx.Sink.Items, item => item.RegistrationId == fx.NoKit.Id && item.Type == OpsNotificationTypes.RunnerDns);

            interceptor.Enabled = false;
            await fx.TickAsync();
            var after = await fx.ReloadAsync(fx.NoKit.Id);
            Assert.Equal(RaceStatus.DNS, after.RaceStatus);
            var change = await fx.LastChangeAsync(fx.NoKit.Id);
            Assert.Equal(RaceStatus.Running, change.PreviousStatus);
            Assert.Equal(1, await fx.CountChangesAsync(fx.NoKit.Id));
            Assert.Equal(1, await fx.CountDnsTimelineAsync(fx.NoKit.Id));
        }
    }

    [Fact]
    public async Task C05_Tagged_update_zero_rows_writes_no_history_audit_or_notification()
    {
        Fixture? fx = null;
        var interceptor = new AutoDnsInterceptor(async () =>
        {
            await fx!.WriteChipIndependentAsync(fx.GunOnly.Id, fx.NowUtc.AddMinutes(-1));
        });
        await using (fx = await Fixture.CreateAsync(interceptor))
        {
            await fx.PrepareGunStartAsync();
            interceptor.TargetId = fx.GunOnly.Id;
            fx.Audit.Actions.Clear();
            fx.Sink.Items.Clear();
            await fx.TickAsync();
            Assert.True(interceptor.SawTaggedUpdate);
            Assert.True(interceptor.Interleaved);
            Assert.Contains(0, interceptor.Rows);
            Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
            Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
            Assert.Equal(0, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
            Assert.DoesNotContain(fx.Audit.Actions, a => a.Action == EventAudit.RunnerAutoDns && a.ResourceId == fx.GunOnly.Id.ToString());
            Assert.DoesNotContain(fx.Sink.Items, i => i.RegistrationId == fx.GunOnly.Id && i.Type == OpsNotificationTypes.RunnerDns);
        }
    }

    [Fact]
    public async Task C06_Rollback_does_not_publish_dns_side_effects_retry_does()
    {
        var fail = true;
        await using var fx = await Fixture.CreateAsync(new FailHistoryInterceptor(() => fail));
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.DoesNotContain(fx.Audit.Actions, a => a.Action == EventAudit.RunnerAutoDns && a.ResourceId == fx.GunOnly.Id.ToString());
        Assert.DoesNotContain(fx.Sink.Items, i => i.RegistrationId == fx.GunOnly.Id && i.Type == OpsNotificationTypes.RunnerDns);
        Assert.Contains(fx.Audit.Actions, a => a.Action == EventAudit.RunnerAutoStarted && a.ResourceId == fx.GunOnly.Id.ToString());

        fail = false;
        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Contains(fx.Audit.Actions, a => a.Action == EventAudit.RunnerAutoDns && a.ResourceId == fx.GunOnly.Id.ToString());
        Assert.Contains(fx.Sink.Items, i => i.RegistrationId == fx.GunOnly.Id && i.Type == OpsNotificationTypes.RunnerDns);
    }

    [Fact]
    public async Task C09_Cancellation_after_update_before_history_rolls_back_and_skips_side_effects()
    {
        using var cts = new CancellationTokenSource();
        await using var fx = await Fixture.CreateAsync(new CancelAfterTaggedUpdateInterceptor(cts));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fx.TickAsync(cts.Token));
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(0, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
        Assert.DoesNotContain(fx.Audit.Actions, a => a.Action == EventAudit.RunnerAutoDns);
        Assert.DoesNotContain(fx.Sink.Items, i => i.Type == OpsNotificationTypes.RunnerDns);
    }

    [Fact]
    public async Task D06_End_session_then_next_tick_applies_auto_dns()
    {
        await using var fx = await Fixture.CreateAsync(useRealRoster: true);
        var created = await fx.Book!.CreateAsync(fx.Race.Id, fx.Distance.Id, null, 3);
        Assert.True(fx.RealRoster!.IsProtected(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id));
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);

        var ended = await fx.Book.EndAsync(created.RunId, confirmDiscard: false);
        Assert.True(ended.Ended);
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);

        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(1, await fx.CountChangesAsync(fx.GunOnly.Id));
        Assert.Equal(1, await fx.CountDnsTimelineAsync(fx.GunOnly.Id));
    }

    [Fact]
    public async Task D07_Unconfirmed_end_keeps_protection_and_skips_dns()
    {
        await using var fx = await Fixture.CreateAsync(useRealRoster: true);
        var created = await fx.Book!.CreateAsync(fx.Race.Id, fx.Distance.Id, null, 3);
        await fx.Book.StartAsync(created.RunId);
        var refused = await fx.Book.EndAsync(created.RunId, confirmDiscard: false);
        Assert.True(refused.RequiresConfirmation);
        Assert.NotNull(fx.Book.SnapshotOf(created.RunId));
        Assert.True(fx.RealRoster!.IsProtected(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id));
        await fx.TickAsync();
        Assert.NotEqual(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(0, await fx.CountChangesAsync(fx.GunOnly.Id));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _keepAlive;
        private readonly ServiceProvider _services;
        private readonly string _cs;
        public RaceEvent Race { get; }
        public EventDistance Distance { get; }
        public EventRegistration GunOnly { get; }
        public EventRegistration NoKit { get; }
        public DateTime NowUtc { get; }
        public DateTime GunUtc { get; }
        public RecordingBus Audit { get; }
        public RecordingSink Sink { get; }
        public SimulationSessionBook? Book { get; }
        public ActiveSimulationRoster? RealRoster { get; }

        private Fixture(
            SqliteConnection keepAlive, ServiceProvider services, string cs, RaceEvent race, EventDistance distance,
            EventRegistration gunOnly, EventRegistration noKit, DateTime nowUtc, DateTime gunUtc,
            RecordingBus audit, RecordingSink sink, SimulationSessionBook? book, ActiveSimulationRoster? roster)
        {
            _keepAlive = keepAlive;
            _services = services;
            _cs = cs;
            Race = race;
            Distance = distance;
            GunOnly = gunOnly;
            NoKit = noKit;
            NowUtc = nowUtc;
            GunUtc = gunUtc;
            Audit = audit;
            Sink = sink;
            Book = book;
            RealRoster = roster;
        }

        public static async Task<Fixture> CreateAsync(IInterceptor? interceptor = null, bool useRealRoster = false)
        {
            var cs = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
            var keepAlive = new SqliteConnection(cs);
            await keepAlive.OpenAsync();
            await using (var setup = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(keepAlive).Options))
            {
                var script = setup.Database.GenerateCreateScript()
                    .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
                    .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
                    .Replace("{", "{{", StringComparison.Ordinal)
                    .Replace("}", "}}", StringComparison.Ordinal);
                await setup.Database.ExecuteSqlRawAsync(script);
            }

            var nowUtc = new DateTime(2026, 12, 22, 3, 10, 0, DateTimeKind.Utc);
            var gunUtc = nowUtc.AddMinutes(-10);
            var today = RaceLocalTime.Today(nowUtc);
            var gunLocal = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(gunUtc, RaceLocalTime.Zone));
            var race = OpenRace(today, gunLocal);
            var distance = race.Distances.Single();
            var chip = Runner(race, distance, "C001", kit: true);
            chip.RecordChipStart(nowUtc.AddMinutes(-9));
            var gunOnly = Runner(race, distance, "G001", kit: true);
            var noKit = Runner(race, distance, "N001", kit: false);
            await using (var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(keepAlive).Options))
            {
                db.RaceEvents.Add(race);
                db.Registrations.AddRange(chip, gunOnly, noKit);
                await db.SaveChangesAsync();
            }

            var audit = new RecordingBus();
            var sink = new RecordingSink();
            SimulationSessionBook? book = null;
            ActiveSimulationRoster? roster = null;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Simulation:Enabled"] = "true"
            }).Build());
            services.AddDbContext<EventDbContext>(builder =>
            {
                builder.UseSqlite(cs);
                if (interceptor is not null) builder.AddInterceptors(interceptor);
            });
            services.AddSingleton<IEventBus>(audit);
            services.AddSingleton<IOpsNotificationSink>(sink);
            if (useRealRoster)
            {
                book = new SimulationSessionBook(
                    new FixedField(race.Id, distance.Id, gunOnly),
                    new NoopCommit(),
                    new NoopSimulationBroadcaster(),
                    new MemoryJournal());
                roster = new ActiveSimulationRoster(book);
                services.AddSingleton<IActiveSimulationRoster>(roster);
            }

            return new Fixture(keepAlive, services.BuildServiceProvider(), cs, race, distance, gunOnly, noKit, nowUtc, gunUtc, audit, sink, book, roster);
        }

        public Task TickAsync(CancellationToken ct = default) => TickAt(NowUtc, ct);

        public Task PrepareGunStartAsync() => TickAt(GunUtc.AddMinutes(1));

        public Task TickAt(DateTime now, CancellationToken ct = default)
        {
            var monitor = new RaceStartMonitor(
                _services.GetRequiredService<IServiceScopeFactory>(),
                new FixedClock(now),
                NullLogger<RaceStartMonitor>.Instance);
            return monitor.TickAsync(now, ct);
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

        public async Task SetRaceStatusIndependentAsync(Guid id, RaceStatus status)
        {
            await using             var connection = new SqliteConnection(_cs + ";Default Timeout=2");
            await connection.OpenAsync();
            Assert.NotSame(_keepAlive, connection);
            await using var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options);
            await db.Registrations.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.RaceStatus, status));
        }

        public async Task WriteChipIndependentAsync(Guid id, DateTime atUtc)
        {
            await using             var connection = new SqliteConnection(_cs + ";Default Timeout=2");
            await connection.OpenAsync();
            Assert.NotSame(_keepAlive, connection);
            await using var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options);
            var reg = await db.Registrations.SingleAsync(x => x.Id == id);
            Assert.True(reg.RecordChipStart(atUtc));
            await db.SaveChangesAsync();
        }

        private EventDbContext OpenDb()
            => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_keepAlive).Options);

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            await _keepAlive.DisposeAsync();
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

        private static EventRegistration Runner(RaceEvent race, EventDistance distance, string bib, bool kit)
        {
            var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Runner " + bib, bib + "@test.vn",
                "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
            reg.MarkPaidPendingApproval();
            reg.Confirm(bib);
            if (kit)
            {
                reg.CheckIn(Staff, DateTime.UtcNow);
                reg.ConfirmKitCollected(Staff, DateTime.UtcNow);
            }

            return reg;
        }
    }

    private sealed class AutoDnsInterceptor(Func<Task> beforeUpdate) : DbCommandInterceptor
    {
        public bool Enabled { get; set; } = true;
        public Guid TargetId { get; set; }
        public bool SawTaggedUpdate { get; private set; }
        public bool Interleaved { get; private set; }
        private int _passageHits;
        public List<int> Rows { get; } = [];
        public int LastRows => Rows.Count == 0 ? -1 : Rows[^1];
        public bool ZeroRowSeen => Rows.Contains(0);
        public int? LastRowsFor(Guid _) => Rows.Count == 0 ? null : Rows[^1];

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await Maybe(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await Maybe(command);
            return result;
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (IsAutoDnsUpdate(command.CommandText))
            {
                Rows.Add(result);
            }

            return ValueTask.FromResult(result);
        }

        private static bool IsAutoDnsUpdate(string sql)
            => sql.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
               && sql.Contains("event_registrations", StringComparison.OrdinalIgnoreCase)
               && (sql.Contains(RaceStartMonitor.AutoDnsUpdateTag, StringComparison.Ordinal)
                   || (sql.Contains("StartChipAtUtc", StringComparison.OrdinalIgnoreCase)
                       && sql.Contains("checkpoint_passages", StringComparison.OrdinalIgnoreCase)));

        private async Task Maybe(DbCommand command)
        {
            if (!Enabled)
            {
                return;
            }

            if (IsAutoDnsUpdate(command.CommandText))
            {
                SawTaggedUpdate = true;
            }

            if (!Interleaved
                && TargetId != Guid.Empty
                && command.CommandText.Contains("checkpoint_passages", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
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

    private sealed class FailHistoryInterceptor(Func<bool> shouldFail) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (shouldFail() && eventData.Context!.ChangeTracker.Entries<RaceStatusChange>().Any())
            {
                throw new InvalidOperationException("history");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class CancelAfterTaggedUpdateInterceptor(CancellationTokenSource cts) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<RaceStatusChange>().Any())
            {
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class RecordingBus : IEventBus
    {
        public List<AuditRecordIntegrationEvent> Actions { get; } = [];

        public Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default) where TEvent : class
        {
            if (@event is AuditRecordIntegrationEvent audit) Actions.Add(audit);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingSink : IOpsNotificationSink
    {
        public List<OpsNotificationInput> Items { get; } = [];

        public Task RecordAsync(IReadOnlyCollection<OpsNotificationInput> items, CancellationToken cancellationToken = default)
        {
            Items.AddRange(items);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedField(Guid eventId, Guid distanceId, EventRegistration athlete) : ISimulationFieldSource
    {
        public Task<SimulationField> LoadAsync(Guid requestedEventId, Guid requestedDistanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(new SimulationField
            {
                EventId = requestedEventId == Guid.Empty ? eventId : requestedEventId,
                DistanceId = requestedDistanceId == Guid.Empty ? distanceId : requestedDistanceId,
                Title = "Demo",
                DistanceKm = 0.05,
                Polyline = [new SimulationCoursePoint(10, 106), new SimulationCoursePoint(10.1, 106.1)],
                Checkpoints =
                [
                    new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                    new SimulationCourseCheckpoint("finish", "Finish", 0.05, 10.1, 106.1, "finish")
                ],
                Eligible = [new SimulationAthleteSeed(athlete.Id, athlete.BibNumber!, athlete.FullName, "chip")]
            });
    }

    private sealed class NoopCommit : ISimulationCommitGateway
    {
        public Task<RaceDay.Modules.Event.Contracts.Simulation.SimulationCommitBatch> CommitAsync(
            RaceDay.Modules.Event.Contracts.Simulation.SimulationCommitCommand command,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new RaceDay.Modules.Event.Contracts.Simulation.SimulationCommitBatch(true, null, []));
    }

    private sealed class MemoryJournal : ISimulationJournalGateway
    {
        public Task<SimulationJournalEntry?> FindOperationAsync(Guid operationId, CancellationToken ct = default)
            => Task.FromResult<SimulationJournalEntry?>(null);
        public Task<SimulationJournalEntry> AppendAsync(SimulationJournalEntry entry, CancellationToken ct = default)
            => Task.FromResult(entry);
        public Task<SimulationJournalPage> ReadAsync(SimulationJournalQuery query, CancellationToken ct = default)
            => Task.FromResult(new SimulationJournalPage([], null));
        public Task<IReadOnlyList<SimulationJournalRun>> RunsAsync(Guid eventId, Guid distanceId, string checkpointId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SimulationJournalRun>>([]);
        public Task<long> VersionAsync(Guid eventId, Guid distanceId, string checkpointId, CancellationToken ct = default)
            => Task.FromResult(0L);
        public Task<CheckpointResultExport?> GetExportAsync(Guid runId, string checkpointId, CancellationToken ct = default)
            => Task.FromResult<CheckpointResultExport?>(null);
        public Task<CheckpointResultExport> SubmitExportAsync(CheckpointResultExport export, SimulationJournalEntry entry, CancellationToken ct = default)
            => Task.FromResult(export);
    }

    private sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }
}
