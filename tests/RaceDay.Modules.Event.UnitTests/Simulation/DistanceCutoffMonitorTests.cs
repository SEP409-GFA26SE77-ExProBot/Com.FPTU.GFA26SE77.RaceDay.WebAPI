using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Modules.Simulation.Contracts;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

/// <summary>Hết cut-off mà cự ly chưa kết thúc → còn trên đường DNF, chưa xuất phát DNS, cự ly kết thúc, đủ cự ly thì giải kết thúc.</summary>
public sealed class DistanceCutoffMonitorTests : IAsyncLifetime
{
    private static readonly DateOnly RaceDate = new(2026, 12, 22);
    /// <summary>13:00 giờ Việt Nam ngày thi đấu.</summary>
    private static readonly DateTime CutoffUtc = new(2026, 12, 22, 6, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DueUtc = CutoffUtc + DistanceCutoffMonitor.GracePeriod;

    private readonly string _cs = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
    private SqliteConnection _keepAlive = null!;
    private readonly IActiveSimulationRoster _simulation = Substitute.For<IActiveSimulationRoster>();
    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        _keepAlive = new SqliteConnection(_cs);
        await _keepAlive.OpenAsync();
        _simulation.GetProtection(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns((ActiveSimulationProtection?)null);
        _services = new ServiceCollection()
            .AddDbContext<EventDbContext>(x => x.UseSqlite(_cs))
            .AddSingleton(TimeProvider.System)
            .AddSingleton(_simulation)
            .AddSingleton(Substitute.For<IStartScanExistsQuery>())
            .AddScoped<IRaceEventRepository, RaceEventRepository>()
            .AddScoped<IEventRegistrationRepository, EventRegistrationRepository>()
            .AddScoped<IRaceStatusChangeRepository, RaceStatusChangeRepository>()
            .AddScoped<IEventUnitOfWork, EventUnitOfWork>()
            .AddScoped<DistanceCloseOut>()
            .AddScoped<IDistanceCompletion, DistanceCompletion>()
            .BuildServiceProvider();
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript()
            .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
            .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
            .Replace("{", "{{", StringComparison.Ordinal)
            .Replace("}", "}}", StringComparison.Ordinal));
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _keepAlive.DisposeAsync();
    }

    private EventDbContext Db() => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_cs).Options);

    private Task TickAsync(DateTime nowUtc) => new DistanceCutoffMonitor(
        _services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
        NullLogger<DistanceCutoffMonitor>.Instance).TickAsync(nowUtc, default);

    /// <summary>Giải đang chạy; mỗi cự ly xuất phát 10:00 với cut-off đã cho.</summary>
    private async Task<RaceEvent> SaveRaceAsync(params TimeOnly?[] cutoffs)
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", RaceDate, new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 200);
        race.ReplaceDistances(cutoffs.Select((cutoff, i) =>
        {
            var distance = EventDistance.Create(race.Id, $"{i + 1}K", i + 1, 100, 0,
                startAt: new TimeOnly(10, 0), endAt: cutoff);
            distance.SetBibConfig($"{i + 1}", 1, 100);
            return distance;
        }).ToList());
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(race, RaceEventStatus.Closed);
        Assert.True(race.TryStartRace(CutoffUtc.AddHours(-3)));
        await using var db = Db();
        db.RaceEvents.Add(race);
        await db.SaveChangesAsync();
        return race;
    }

    private async Task<Guid> AddRunnerAsync(RaceEvent race, int distance, bool running = true, bool finished = false)
    {
        var bib = Guid.NewGuid().ToString("N")[..6];
        var reg = EventRegistration.Create(race.Id, race.Distances.ElementAt(distance).Id, Guid.NewGuid(), "A", $"{bib}@test.vn",
            "0900000000", null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm(bib);
        if (running) reg.RecordChipStart(CutoffUtc.AddHours(-3));
        if (finished) reg.SetLeaderboardResult(CutoffUtc.AddHours(-3), CutoffUtc.AddHours(-1), 7200);
        await using var db = Db();
        db.Registrations.Add(reg);
        await db.SaveChangesAsync();
        return reg.Id;
    }

    private async Task<RaceEvent> LoadAsync(Guid id)
    {
        await using var db = Db();
        return await db.RaceEvents.AsNoTracking().Include(x => x.Distances).SingleAsync(x => x.Id == id);
    }

    private async Task<RaceStatus> RaceStatusAsync(Guid id)
    {
        await using var db = Db();
        return await db.Registrations.Where(x => x.Id == id).Select(x => x.RaceStatus).SingleAsync();
    }

    [Fact]
    public async Task Cutoff_closes_every_runner_without_a_result_and_ends_the_race_after_the_grace_period()
    {
        var race = await SaveRaceAsync(new TimeOnly(13, 0));
        var running = await AddRunnerAsync(race, 0);
        var finished = await AddRunnerAsync(race, 0, finished: true);
        var notStarted = await AddRunnerAsync(race, 0, running: false);

        await TickAsync(DueUtc.AddSeconds(-1));
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(race.Id)).Status);
        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(running));

        await TickAsync(DueUtc);
        var ended = await LoadAsync(race.Id);
        Assert.Equal(RaceEventStatus.Completed, ended.Status);
        Assert.Equal(DueUtc, ended.Distances.Single().FinishedAtUtc);
        Assert.Equal(RaceStatus.DNF, await RaceStatusAsync(running));
        Assert.Equal(RaceStatus.Finished, await RaceStatusAsync(finished));
        Assert.Equal(RaceStatus.DNS, await RaceStatusAsync(notStarted));

        await TickAsync(DueUtc.AddMinutes(1));
        await using var db = Db();
        var changes = await db.RaceStatusChanges.ToListAsync();
        Assert.Equal(2, changes.Count);
        Assert.All(changes, x => Assert.Equal((Guid.Empty, DueUtc), (x.ChangedByUserId, x.ChangedAtUtc)));
        Assert.Contains("13:00", changes.Single(x => x.RegistrationId == running).Reason);
        Assert.Equal(DistanceCloseOut.DnsReason, changes.Single(x => x.RegistrationId == notStarted).Reason);
    }

    [Fact]
    public async Task Cutoff_waits_for_a_simulation_run_that_is_not_committed_yet()
    {
        var race = await SaveRaceAsync(new TimeOnly(13, 0));
        var running = await AddRunnerAsync(race, 0);
        var checkedInOnly = await AddRunnerAsync(race, 0, running: false);
        var distanceId = race.Distances.Single().Id;
        ActiveSimulationProtection Protection(bool active) => new(
            race.Id, distanceId, Guid.NewGuid(), 1, active, !active, null, new HashSet<Guid> { running, checkedInOnly });

        _simulation.GetProtection(race.Id, distanceId).Returns(Protection(active: true));
        await TickAsync(DueUtc);
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(race.Id)).Status);
        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(running));
        Assert.Equal(RaceStatus.NotStarted, await RaceStatusAsync(checkedInOnly));

        _simulation.GetProtection(race.Id, distanceId).Returns(Protection(active: false));
        await TickAsync(DueUtc.AddMinutes(1));
        Assert.Equal(RaceEventStatus.Completed, (await LoadAsync(race.Id)).Status);
        Assert.Equal(RaceStatus.DNF, await RaceStatusAsync(running));
        Assert.Equal(RaceStatus.DNS, await RaceStatusAsync(checkedInOnly));
    }

    [Fact]
    public async Task Race_keeps_running_until_the_last_distance_reaches_its_cutoff()
    {
        var race = await SaveRaceAsync(new TimeOnly(13, 0), new TimeOnly(14, 0));
        await AddRunnerAsync(race, 0);
        var second = await AddRunnerAsync(race, 1);

        await TickAsync(DueUtc);
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(race.Id)).Status);
        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(second));

        await TickAsync(DueUtc.AddHours(1));
        Assert.Equal(RaceEventStatus.Completed, (await LoadAsync(race.Id)).Status);
        Assert.Equal(RaceStatus.DNF, await RaceStatusAsync(second));
    }

    [Fact]
    public async Task Cutoff_after_midnight_ends_the_race_the_next_day()
    {
        var race = await SaveRaceAsync((TimeOnly?)null);
        var running = await AddRunnerAsync(race, 0);
        await using (var db = Db())
        {
            var tracked = await db.RaceEvents.Include(x => x.Distances).SingleAsync(x => x.Id == race.Id);
            tracked.RescheduleDistanceStart(tracked.Distances.Single().Id, RaceDate, new TimeOnly(23, 0));
            await db.SaveChangesAsync();
        }

        // 01:00 giờ Việt Nam ngày 23/12.
        var cutoffUtc = new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc);
        await TickAsync(cutoffUtc.AddHours(-2).AddMinutes(5));
        await TickAsync(cutoffUtc.AddMinutes(1));
        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(running));

        await TickAsync(cutoffUtc + DistanceCutoffMonitor.GracePeriod);
        Assert.Equal(RaceStatus.DNF, await RaceStatusAsync(running));
        Assert.Equal(RaceEventStatus.Completed, (await LoadAsync(race.Id)).Status);
    }

    [Fact]
    public async Task Distance_on_the_next_day_ends_at_the_cutoff_of_that_day()
    {
        var race = await SaveRaceAsync(new TimeOnly(13, 0), new TimeOnly(13, 0));
        var first = await AddRunnerAsync(race, 0);
        var nextDay = await AddRunnerAsync(race, 1);
        await using (var db = Db())
        {
            var distance = await db.Distances.SingleAsync(x => x.Id == race.Distances.ElementAt(1).Id);
            distance.KeepStartDate(RaceDate.AddDays(1));
            await db.SaveChangesAsync();
        }

        await TickAsync(DueUtc);
        Assert.Equal((RaceStatus.DNF, RaceStatus.Running), (await RaceStatusAsync(first), await RaceStatusAsync(nextDay)));
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(race.Id)).Status);

        await TickAsync(DueUtc.AddDays(1));
        Assert.Equal(RaceStatus.DNF, await RaceStatusAsync(nextDay));
        Assert.Equal(RaceEventStatus.Completed, (await LoadAsync(race.Id)).Status);
    }

    [Fact]
    public async Task Distance_without_cutoff_or_with_an_old_cutoff_is_left_alone()
    {
        var noCutoff = await SaveRaceAsync((TimeOnly?)null);
        var a = await AddRunnerAsync(noCutoff, 0);
        var old = await SaveRaceAsync(new TimeOnly(10, 30));
        var b = await AddRunnerAsync(old, 0);

        await TickAsync(CutoffUtc.AddHours(22));

        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(a));
        Assert.Equal(RaceStatus.Running, await RaceStatusAsync(b));
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(noCutoff.Id)).Status);
        Assert.Equal(RaceEventStatus.InProgress, (await LoadAsync(old.Id)).Status);
    }
}
