using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;

namespace RaceDay.Modules.Event.UnitTests.Persistence;

/// <summary>Các truy vấn cho module khác đọc ngày và khung check-in riêng của cự ly.</summary>
public sealed class DistanceScheduleQueryTests : IAsyncLifetime
{
    private static readonly DateOnly First = new(2027, 6, 1);
    private static readonly DateOnly Third = First.AddDays(2);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly OrganizerStaff _staff = TestStaff.Profile(EventStaffRole.RaceStaff);
    private readonly RaceEvent _race;

    public DistanceScheduleQueryTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", First, new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 200);
        _race.UpdateDraftProfile(null, null, null, null, null, null, null, null, null, null, endDate: Third);
        var ten = EventDistance.Create(_race.Id, "10K", 10, 100, 0, startAt: new TimeOnly(4, 0), endAt: new TimeOnly(7, 0), startDate: Third);
        _race.ReplaceDistances(
        [
            EventDistance.Create(_race.Id, "5K", 5, 100, 0, startAt: new TimeOnly(6, 0), endAt: new TimeOnly(8, 0)),
            ten
        ]);
        _race.SetDistanceCheckInWindow(ten.Id, Third.ToDateTime(new TimeOnly(1, 0)), Third.ToDateTime(new TimeOnly(3, 30)));
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(_race, RaceEventStatus.Approved);
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript()
            .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
            .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
            .Replace("{", "{{", StringComparison.Ordinal)
            .Replace("}", "}}", StringComparison.Ordinal));
        db.RaceEvents.Add(_race);
        db.OrganizerStaffProfiles.Add(_staff);
        db.StaffMembers.Add(TestStaff.Member(_race.Id, _staff));
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    private EventDbContext Db() => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection).Options);

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task ListRaceDayEvents_FindsTheEvent_OnTheDayOfEachDistance(int day, bool found)
    {
        await using var db = Db();
        var date = First.AddDays(day);

        var events = await new EventCutoffScheduleQuery(db).ListRaceDayEventsAsync(date, date);

        Assert.Equal(found, events.Count == 1);
        Assert.All(events, x => Assert.Equal(
            [("5K", (DateOnly?)null), ("10K", Third)],
            x.Distances.OrderByDescending(d => d.Name).Select(d => (d.Name, d.StartDate))));
    }

    [Fact]
    public async Task OrganizerAccess_ReturnsTheFirstStartAndTheOwnCheckInWindows()
    {
        await using var db = Db();

        var info = await new EventOrganizerAccessQuery(db).GetAsync(_race.Id);

        Assert.Equal(DateTimeOffset.Parse("2027-06-01T06:00:00+07:00"), info!.StartsAtUtc);
        Assert.Null(info.StaffCheckInOpensAtUtc);
        var own = Assert.Single(info.DistanceCheckIns!);
        Assert.Equal(DateTimeOffset.Parse("2027-06-03T01:00:00+07:00"), own.OpensAtUtc);
        Assert.Equal(DateTimeOffset.Parse("2027-06-03T03:30:00+07:00"), own.ClosesAtUtc);
    }

    [Fact]
    public async Task StaffAssignments_ShowTheFirstStartOfTheEventDay()
    {
        await using var db = Db();
        var repository = new EventStaffMemberRepository(db);

        var all = await repository.ListByProfileWithEventsAsync(_staff.Id);
        var open = await repository.ListOpenByProfilesWithEventsAsync([_staff.Id]);

        Assert.All([Assert.Single(all), Assert.Single(open)],
            x => Assert.Equal((First, new TimeOnly(6, 0)), (x.EventDate, x.StartTime)));
    }
}
