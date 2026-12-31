using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Packages;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>
/// Lượt quét thật của RegistrationWindowHostedService với EF (SQLite in-memory).
/// Mỗi lượt quét dùng DbContext mới, giống job chạy trong scope riêng: nếu truy vấn thiếu Include(Distances)
/// thì giải Approved không bao giờ tự mở (lỗi gặp ở giải "RaceDay Map Test").
/// </summary>
public class RegistrationWindowSweepTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);

    private EventDbContext Db() => new(new DbContextOptionsBuilder<EventDbContext>()
        .UseSqlite(_connection)
        .ReplaceService<IModelCustomizer, SqliteModelCustomizer>()
        .Options);

    /// <summary>
    /// Model có default SQL riêng của Postgres ('[]'::jsonb) làm EnsureCreated trên SQLite lỗi
    /// ("unrecognized token ':'"). Chỉ bỏ các default đó trong test; model production không đổi.
    /// </summary>
    private sealed class SqliteModelCustomizer(ModelCustomizerDependencies dependencies)
        : ModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
            {
                if (property.GetDefaultValueSql()?.Contains("::", StringComparison.Ordinal) == true)
                    property.SetDefaultValueSql(null);
            }
        }
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var db = Db();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    private static RaceEvent NewApproved(string name, DateTime? opensAt, DateOnly? raceDate = null)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            name,
            "Ho Hoan Kiem, Ha Noi",
            raceDate ?? new DateOnly(2027, 6, 1),
            new GeoPoint(21.0285, 105.8542),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"),
            totalRunnersCap: 50,
            tagline: "Sweep test");

        var distance = EventDistance.Create(
            race.Id,
            "5K",
            5,
            capacity: 50,
            price: 100_000,
            color: "#FC4C02",
            type: "5K",
            routeGeometryJson: "{}",
            checkpoints:
            [
                ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
                ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
            ]);
        distance.SetBibConfig(null, 1, 50);
        race.ReplaceDistances([distance]);
        race.ReplaceDocuments(
        [
            EventDocument.Create(race.Id, "official-letter", "Official letter", "letter.pdf", "/files/letter.pdf", required: true),
            EventDocument.Create(race.Id, "security", "Security plan", "security.pdf", "/files/security.pdf", required: true),
            EventDocument.Create(race.Id, "plan", "Kế hoạch", "plan.pdf", "/files/plan.pdf", required: true),
            EventDocument.Create(race.Id, "rules", "Điều lệ", "rules.pdf", "/files/rules.pdf", required: true)
        ]);
        race.SetRegistrationOpensAt(opensAt);
        race.SubmitForApproval();
        race.Approve();
        return race;
    }

    private async Task<Guid> SaveAsync(RaceEvent race)
    {
        await using var db = Db();
        db.RaceEvents.Add(race);
        await db.SaveChangesAsync();
        return race.Id;
    }

    private async Task<RaceEventStatus> StatusAsync(Guid id)
    {
        await using var db = Db();
        return await db.RaceEvents.Where(e => e.Id == id).Select(e => e.Status).SingleAsync();
    }

    [Fact]
    public async Task Sweep_Opens_Approved_Event_Whose_Window_Started()
    {
        var id = await SaveAsync(NewApproved("Due", Now.AddHours(-1)));

        await using var sweepDb = Db(); // DbContext mới, chưa track cự ly
        var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal((1, 0), (opened, closed));
        Assert.Equal(RaceEventStatus.RegistrationOpen, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Leaves_Event_Approved_Before_OpensAt()
    {
        var id = await SaveAsync(NewApproved("Early", Now.AddMinutes(1)));

        await using var sweepDb = Db();
        var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal((0, 0), (opened, closed));
        Assert.Equal(RaceEventStatus.Approved, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Does_Not_Open_Event_Whose_Window_Already_Ended()
    {
        var id = await SaveAsync(NewApproved("Expired window", Now.AddDays(-3), new DateOnly(2027, 1, 5)));

        await using var sweepDb = Db();
        var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal((0, 0), (opened, closed));
        Assert.Equal(RaceEventStatus.Approved, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Does_Not_Open_Event_Without_OpensAt()
    {
        var id = await SaveAsync(NewApproved("No window", null));

        await using var sweepDb = Db();
        var (opened, _) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal(0, opened);
        Assert.Equal(RaceEventStatus.Approved, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Does_Not_Open_Event_With_Expired_Package()
    {
        var race = NewApproved("Expired package", Now.AddHours(-1));
        race.SetPackageInfo(Guid.NewGuid(), Now.AddMinutes(-1));
        var id = await SaveAsync(race);

        await using var sweepDb = Db();
        var (opened, _) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal(0, opened);
        Assert.Equal(RaceEventStatus.Approved, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Closes_Open_Event_When_ClosesAt_Reached()
    {
        var race = NewApproved("To close", Now.AddDays(-2), new DateOnly(2027, 1, 6));
        Assert.True(race.TryAutoOpenRegistration(Now.AddDays(-1)));
        var id = await SaveAsync(race);

        await using var sweepDb = Db();
        var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now.AddDays(1));

        Assert.Equal((0, 1), (opened, closed));
        Assert.Equal(RaceEventStatus.InProgress, await StatusAsync(id));
    }

    [Fact]
    public async Task Sweep_Starts_Closed_Event_At_Its_Start_Time_And_Leaves_Old_Ones()
    {
        var today = new DateOnly(2027, 1, 5); // Now = 10:00 giờ Việt Nam
        async Task<Guid> SaveClosedAsync(string name, DateOnly date, TimeOnly start)
        {
            var race = NewApproved(name, Now.AddDays(-20));
            race.OpenRegistration();
            race.RescheduleDistanceStart(race.Distances.Single().Id, date, start);
            race.CloseRegistration();
            return await SaveAsync(race);
        }

        var due = await SaveClosedAsync("Due start", today, new TimeOnly(10, 0));
        var later = await SaveClosedAsync("Later start", today, new TimeOnly(10, 1));
        var old = await SaveClosedAsync("Old", today.AddDays(-1), new TimeOnly(6, 0));

        await using (var sweepDb = Db())
        {
            await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);
        }

        Assert.Equal(RaceEventStatus.InProgress, await StatusAsync(due));
        Assert.Equal(RaceEventStatus.Closed, await StatusAsync(later));
        Assert.Equal(RaceEventStatus.Closed, await StatusAsync(old));
    }

    [Fact]
    public async Task Sweep_Handles_Many_Events_And_Is_Idempotent()
    {
        var due1 = await SaveAsync(NewApproved("Due 1", Now.AddHours(-2)));
        var due2 = await SaveAsync(NewApproved("Due 2", Now.AddMinutes(-5)));
        var early = await SaveAsync(NewApproved("Early", Now.AddHours(5)));

        await using (var first = Db())
        {
            var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(first, Now);
            Assert.Equal((2, 0), (opened, closed));
        }

        await using (var second = Db())
        {
            var (opened, closed) = await RegistrationWindowHostedService.SweepAsync(second, Now);
            Assert.Equal((0, 0), (opened, closed));
        }

        Assert.Equal(RaceEventStatus.RegistrationOpen, await StatusAsync(due1));
        Assert.Equal(RaceEventStatus.RegistrationOpen, await StatusAsync(due2));
        Assert.Equal(RaceEventStatus.Approved, await StatusAsync(early));
    }

    [Fact]
    public async Task Sweep_Does_Not_Reopen_Suspended_Event()
    {
        var race = NewApproved("Suspended", Now.AddHours(-1));
        race.SuspendByManager("Vi phạm quy định nền tảng");
        var id = await SaveAsync(race);

        await using var sweepDb = Db();
        var (opened, _) = await RegistrationWindowHostedService.SweepAsync(sweepDb, Now);

        Assert.Equal(0, opened);
        Assert.Equal(RaceEventStatus.Suspended, await StatusAsync(id));
    }
}
