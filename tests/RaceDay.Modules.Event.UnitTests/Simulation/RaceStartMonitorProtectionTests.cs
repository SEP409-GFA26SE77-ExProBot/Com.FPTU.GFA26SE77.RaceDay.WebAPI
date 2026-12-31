using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public class RaceStartMonitorProtectionTests
{
    private static readonly Guid Organizer = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Staff = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task A01_A11_Without_roster_auto_dns_still_marks_unstarted_runners()
    {
        await using var fx = await Fixture.CreateAsync(simulationEnabled: false);
        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.Chip.Id)).RaceStatus);
    }

    [Fact]
    public async Task A02_A03_Ready_or_running_roster_protects_gun_only_runner()
    {
        await using var fx = await Fixture.CreateAsync();
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id);
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.Null(gun.StartChipAtUtc);
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.Outsider.Id)).RaceStatus);
    }

    [Fact]
    public async Task A08_A09_A10_Outsider_other_distance_and_other_event_are_not_protected()
    {
        await using var fx = await Fixture.CreateAsync();
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id);
        fx.Roster.Protect(Guid.NewGuid(), fx.Distance.Id, fx.Outsider.Id);
        fx.Roster.Protect(fx.Race.Id, Guid.NewGuid(), fx.Outsider.Id);
        await fx.TickAsync();
        Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.Outsider.Id)).RaceStatus);
    }

    [Fact]
    public async Task A12_A13_Group_ticket_not_started_is_protected_only_when_on_roster()
    {
        await using var fx = await Fixture.CreateAsync();
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GroupTicket.Id);
        await fx.TickAsync();
        var grouped = await fx.ReloadAsync(fx.GroupTicket.Id);
        Assert.Equal(RaceStatus.NotStarted, grouped.RaceStatus);
        Assert.Null(grouped.StartedAtUtc);
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GroupOutsider.Id)).RaceStatus);
    }

    [Fact]
    public async Task A14_Chip_start_is_never_auto_dns()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.TickAsync();
        Assert.Equal(RaceStatus.Running, (await fx.ReloadAsync(fx.Chip.Id)).RaceStatus);
        Assert.NotNull((await fx.ReloadAsync(fx.Chip.Id)).StartChipAtUtc);
    }

    [Fact]
    public async Task A15_Roster_protects_runner_whose_chip_is_not_written_yet()
    {
        await using var fx = await Fixture.CreateAsync();
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id);
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Null(gun.StartChipAtUtc);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
    }

    [Fact]
    public async Task Gun_start_still_runs_for_protected_kit_runners()
    {
        await using var fx = await Fixture.CreateAsync(nowOffsetMinutes: 1);
        fx.Roster.Protect(fx.Race.Id, fx.Distance.Id, fx.GunOnly.Id);
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.NotNull(gun.StartedAtUtc);
        Assert.Null(gun.StartChipAtUtc);
    }

    [Fact]
    public async Task Enabled_simulation_without_roster_fails_open_and_still_auto_dns()
    {
        await using var fx = await Fixture.CreateAsync(simulationEnabled: true, registerRoster: false);
        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
    }

    [Fact]
    public async Task Roster_exception_fails_open_without_stopping_the_tick()
    {
        await using var fx = await Fixture.CreateAsync(throwingRoster: true);
        await fx.TickAsync();
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.Outsider.Id)).RaceStatus);
    }

    [Fact]
    public async Task Chip_written_before_monitor_tick_is_not_auto_dns()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.WriteChipAsync(fx.GunOnly.Id, fx.NowUtc.AddMinutes(-1));
        await fx.TickAsync();
        var gun = await fx.ReloadAsync(fx.GunOnly.Id);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.NotNull(gun.StartChipAtUtc);
    }

    [Fact]
    public async Task Distance_on_the_next_day_does_not_start_on_the_event_day()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.EditDistanceAsync(x => x.KeepStartDate(fx.Race.EventDate.AddDays(1)));
        await fx.TickAsync();
        Assert.Equal(RaceStatus.NotStarted, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
        await fx.TickAsync(fx.NowUtc.AddDays(1));
        Assert.Equal(RaceStatus.DNS, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
    }

    [Fact]
    public async Task Distance_that_already_ended_is_left_alone()
    {
        await using var fx = await Fixture.CreateAsync();
        await fx.EditDistanceAsync(x => x.MarkFinished(fx.NowUtc));
        await fx.TickAsync();
        Assert.Equal(RaceStatus.NotStarted, (await fx.ReloadAsync(fx.GunOnly.Id)).RaceStatus);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _services;
        public RaceEvent Race { get; }
        public EventDistance Distance { get; }
        public EventRegistration Chip { get; }
        public EventRegistration GunOnly { get; }
        public EventRegistration Outsider { get; }
        public EventRegistration GroupTicket { get; }
        public EventRegistration GroupOutsider { get; }
        public FakeRoster Roster { get; }
        public DateTime NowUtc { get; }

        private Fixture(
            SqliteConnection connection,
            ServiceProvider services,
            RaceEvent race,
            EventDistance distance,
            EventRegistration chip,
            EventRegistration gunOnly,
            EventRegistration outsider,
            EventRegistration groupTicket,
            EventRegistration groupOutsider,
            FakeRoster roster,
            DateTime nowUtc)
        {
            _connection = connection;
            _services = services;
            Race = race;
            Distance = distance;
            Chip = chip;
            GunOnly = gunOnly;
            Outsider = outsider;
            GroupTicket = groupTicket;
            GroupOutsider = groupOutsider;
            Roster = roster;
            NowUtc = nowUtc;
        }

        public static async Task<Fixture> CreateAsync(
            bool simulationEnabled = true,
            bool registerRoster = true,
            bool throwingRoster = false,
            int nowOffsetMinutes = 10)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options;
            await using (var setup = new EventDbContext(options))
            {
                // ExecuteSqlRaw treats `{` as a format placeholder; double them after stripping Postgres jsonb defaults.
                var script = setup.Database.GenerateCreateScript()
                    .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
                    .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
                    .Replace("{", "{{", StringComparison.Ordinal)
                    .Replace("}", "}}", StringComparison.Ordinal);
                await setup.Database.ExecuteSqlRawAsync(script);
            }

            var nowUtc = new DateTime(2026, 12, 22, 3, 0, 0, DateTimeKind.Utc).AddMinutes(nowOffsetMinutes);
            var today = RaceLocalTime.Today(nowUtc);
            var gunLocal = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc.AddMinutes(-nowOffsetMinutes), RaceLocalTime.Zone));
            var race = OpenRace(today, gunLocal);
            var distance = race.Distances.Single();
            var chip = Runner(race, distance, "C001", kit: true);
            chip.RecordChipStart(nowUtc.AddMinutes(-nowOffsetMinutes + 1));
            var gunOnly = Runner(race, distance, "G001", kit: true);
            var outsider = Runner(race, distance, "O001", kit: true);
            var groupTicket = GroupRunner(race, distance, "T001", "001234567890");
            var groupOutsider = GroupRunner(race, distance, "T002", "001234567891");

            await using (var db = new EventDbContext(options))
            {
                db.RaceEvents.Add(race);
                db.Registrations.AddRange(chip, gunOnly, outsider, groupTicket, groupOutsider);
                await db.SaveChangesAsync();
            }

            var roster = new FakeRoster { ThrowOnLookup = throwingRoster };
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Simulation:Enabled"] = simulationEnabled ? "true" : "false"
            }).Build());
            services.AddDbContext<EventDbContext>(builder => builder.UseSqlite(connection));
            if (registerRoster)
            {
                services.AddSingleton<IActiveSimulationRoster>(roster);
            }

            var provider = services.BuildServiceProvider();
            return new Fixture(connection, provider, race, distance, chip, gunOnly, outsider, groupTicket, groupOutsider, roster, nowUtc);
        }

        public Task TickAsync() => TickAsync(NowUtc);

        public async Task TickAsync(DateTime nowUtc)
        {
            var monitor = new RaceStartMonitor(
                _services.GetRequiredService<IServiceScopeFactory>(),
                new FixedClock(nowUtc),
                NullLogger<RaceStartMonitor>.Instance);
            await monitor.TickAsync(nowUtc, CancellationToken.None);
        }

        public async Task EditDistanceAsync(Action<EventDistance> edit)
        {
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
            edit(await db.Distances.SingleAsync(x => x.Id == Distance.Id));
            await db.SaveChangesAsync();
        }

        public async Task<EventRegistration> ReloadAsync(Guid id)
        {
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
            return await db.Registrations.AsNoTracking().SingleAsync(x => x.Id == id);
        }

        public async Task WriteChipAsync(Guid id, DateTime atUtc)
        {
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
            var reg = await db.Registrations.SingleAsync(x => x.Id == id);
            Assert.True(reg.RecordChipStart(atUtc));
            await db.SaveChangesAsync();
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

        private static EventRegistration GroupRunner(RaceEvent race, EventDistance distance, string bib, string idNumber)
        {
            var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Group " + bib, bib + "@test.vn",
                "0900000000", null, null, idNumber, null, null, null, null, null, null, null, null, "[]", null, null, true,
                groupId: null, isProxy: true);
            reg.RequireTicketClaim(reg.Email);
            reg.MarkPaidPendingApproval();
            reg.Confirm(bib);
            return reg;
        }
    }

    private sealed class FakeRoster : IActiveSimulationRoster
    {
        private readonly HashSet<(Guid EventId, Guid DistanceId, Guid RegistrationId)> _ids = [];
        public bool ThrowOnLookup { get; set; }

        public void Protect(Guid eventId, Guid distanceId, Guid registrationId)
            => _ids.Add((eventId, distanceId, registrationId));

        public bool IsProtected(Guid eventId, Guid distanceId, Guid registrationId)
        {
            if (ThrowOnLookup) throw new InvalidOperationException("roster");
            return _ids.Contains((eventId, distanceId, registrationId));
        }

        public ActiveSimulationProtection? GetProtection(Guid eventId, Guid distanceId) => null;
    }

    private sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }
}
