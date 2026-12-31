using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Events.Update;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>BTC lưu trang cự ly khi đã có dải BIB, và ngày riêng của từng cự ly. Chạy qua repository thật.</summary>
public sealed class ReplaceDistancesTests : IAsyncLifetime
{
    private static readonly Guid Organizer = Guid.NewGuid();
    private static readonly DateOnly First = new(2027, 6, 1);

    private readonly string _cs = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
    private SqliteConnection _keepAlive = null!;
    private readonly ICurrentUserAccessor _current = Substitute.For<ICurrentUserAccessor>();

    public async Task InitializeAsync()
    {
        _keepAlive = new SqliteConnection(_cs);
        await _keepAlive.OpenAsync();
        _current.UserId.Returns(Organizer);
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript()
            .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
            .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
            .Replace("{", "{{", StringComparison.Ordinal)
            .Replace("}", "}}", StringComparison.Ordinal));
    }

    public async Task DisposeAsync() => await _keepAlive.DisposeAsync();

    private EventDbContext Db() => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_cs).Options);

    /// <summary>Giải nháp 01 đến 03/06, quy mô 300: 5K dải 0001–0100 (prefix 5), 10K dải 0101–0200 (prefix 10).</summary>
    private async Task<RaceEvent> SaveRaceAsync()
    {
        var race = RaceEvent.CreateDraft(Organizer, "Run", "Hà Nội", First, new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 300);
        race.UpdateDraftProfile(null, null, null, null, null, null, null, null, null, null, endDate: First.AddDays(2));
        race.SetRegistrationOpensAt(new DateTime(2027, 2, 1, 1, 0, 0, DateTimeKind.Utc));
        var five = EventDistance.Create(race.Id, "5K", 5, 100, 100_000);
        five.SetBibConfig("5", 1, 100);
        var ten = EventDistance.Create(race.Id, "10K", 10, 100, 200_000);
        ten.SetBibConfig("10", 101, 200);
        race.ReplaceDistances([five, ten]);
        await using var db = Db();
        db.RaceEvents.Add(race);
        await db.SaveChangesAsync();
        return race;
    }

    private async Task<RaceEventDto> SaveDistancesAsync(RaceEvent race, params ReplaceDistanceInput[] distances)
    {
        await using var db = Db();
        return await new ReplaceEventDistancesCommandHandler(new RaceEventRepository(db), _current)
            .Handle(new ReplaceEventDistancesCommand(race.Id, distances), default);
    }

    private async Task<List<OrganizerDistanceItemDto>> LoadAsync(RaceEvent race)
    {
        await using var db = Db();
        var detail = await new GetOrganizerDistancesQueryHandler(new RaceEventRepository(db), _current)
            .Handle(new GetOrganizerDistancesQuery(race.Id), default);
        return detail.Distances.OrderBy(d => d.DistanceKm).ToList();
    }

    private static ReplaceDistanceInput Input(EventDistance d, int capacity) => new(d.Name, d.DistanceKm, capacity, d.Price, Id: d.Id);

    [Fact]
    public async Task Handle_MoreSlotsThanTheBibRange_GrowsTheRangeAndPushesTheNextOne()
    {
        var race = await SaveRaceAsync();
        var (five, ten) = (race.Distances.First(), race.Distances.Last());

        await SaveDistancesAsync(race, Input(five, 150), Input(ten, 100));

        var saved = await LoadAsync(race);
        Assert.Equal(
            [("5K", 150, "5", 1, 150), ("10K", 100, "10", 151, 250)],
            saved.Select(d => (d.Name, d.Capacity, d.BibPrefix, d.BibRangeStart, d.BibRangeEnd)));
    }

    [Fact]
    public async Task Handle_NewDistance_WaitsForItsBibRangeAndLeavesTheOthersAlone()
    {
        var race = await SaveRaceAsync();
        var (five, ten) = (race.Distances.First(), race.Distances.Last());

        await SaveDistancesAsync(race, Input(five, 60), Input(ten, 100), new ReplaceDistanceInput("21K", 21, 140, 300_000));

        var saved = await LoadAsync(race);
        Assert.Equal(
            [("5K", (int?)1, (int?)60), ("10K", 101, 200), ("21K", null, null)],
            saved.Select(d => (d.Name, d.BibRangeStart, d.BibRangeEnd)));
    }

    [Fact]
    public async Task Handle_OwnDays_AreStored_AndDaysEqualToTheDefaultAreNot()
    {
        var race = await SaveRaceAsync();
        var (five, ten) = (race.Distances.First(), race.Distances.Last());
        var second = First.AddDays(1);

        var detail = await SaveDistancesAsync(race,
            Input(five, 100) with { StartAt = new(6, 0), EndAt = new(8, 0), StartDate = First, EndDate = First },
            Input(ten, 100) with { StartAt = new(22, 0), EndAt = new(1, 0), StartDate = second, EndDate = second.AddDays(1) });

        var saved = await LoadAsync(race);
        Assert.Equal(
            [((DateOnly?)null, (DateOnly?)null), (second, second.AddDays(1))],
            saved.Select(d => (d.StartDate, d.EndDate)));
        Assert.Equal(
            [((DateOnly?)First, (DateOnly?)First), (second, second.AddDays(1))],
            detail.Distances.OrderBy(d => d.DistanceKm).Select(d => (d.StartDate, d.EndDate)));
    }

    [Fact]
    public async Task Handle_AfterSubmission_IsRefusedAndNothingChanges()
    {
        var race = await SaveRaceAsync();
        await using (var db = Db())
        {
            await db.RaceEvents.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, RaceEventStatus.PendingApproval));
        }

        await Assert.ThrowsAsync<DomainException>(() => SaveDistancesAsync(race, Input(race.Distances.First(), 150)));

        Assert.Equal([(100, (int?)100), (100, 200)], (await LoadAsync(race)).Select(d => (d.Capacity, d.BibRangeEnd)));
    }
}
