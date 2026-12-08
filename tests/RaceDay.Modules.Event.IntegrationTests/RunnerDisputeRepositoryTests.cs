using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;

namespace RaceDay.Modules.Event.IntegrationTests;

public sealed class RunnerDisputeRepositoryTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private EventDbContext _db = null!;
    private readonly Guid _runnerId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 10, 26);

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task RecentEvents_IncludesBothDateBoundaries_ExcludesFutureOldAndOtherRunners()
    {
        var lowerBoundary = await AddEvent(Today.AddMonths(-1));
        var upperBoundary = await AddEvent(Today);
        await AddEvent(Today.AddMonths(-1).AddDays(-1));
        await AddEvent(Today.AddDays(1));
        await AddEvent(Today.AddDays(-1), runnerId: Guid.NewGuid());
        await _db.SaveChangesAsync();

        var query = new RecentJoinedEventQuery(_db);
        var result = await query.ListAsync(_runnerId, Today, 1, 20);

        Assert.Equal(2, result.TotalCount);
        Assert.Equal([upperBoundary.Id, lowerBoundary.Id], result.Items.Select(x => x.Id));
        Assert.Null(await query.GetAsync(Guid.NewGuid(), lowerBoundary.Id, Today));
    }

    [Theory]
    [InlineData(RegistrationStatus.PendingPayment, false)]
    [InlineData(RegistrationStatus.PendingApproval, false)]
    [InlineData(RegistrationStatus.Confirmed, true)]
    [InlineData(RegistrationStatus.Finished, true)]
    [InlineData(RegistrationStatus.Rejected, false)]
    [InlineData(RegistrationStatus.Cancelled, false)]
    public async Task RecentEvents_FiltersRegistrationStatus(RegistrationStatus status, bool eligible)
    {
        var race = await AddEvent(Today, status);
        await _db.SaveChangesAsync();
        var query = new RecentJoinedEventQuery(_db);

        var result = await query.ListAsync(_runnerId, Today, 1, 20);
        var single = await query.GetAsync(_runnerId, race.Id, Today);

        Assert.Equal(eligible ? 1 : 0, result.TotalCount);
        Assert.Equal(eligible, single is not null);
    }

    [Theory]
    [InlineData(RaceEventStatus.Cancelled)]
    [InlineData(RaceEventStatus.Suspended)]
    [InlineData(RaceEventStatus.Draft)]
    [InlineData(RaceEventStatus.Rejected)]
    public async Task RecentEvents_UnavailableEvent_Excluded(RaceEventStatus status)
    {
        var race = await AddEvent(Today);
        _db.Entry(race).Property(x => x.Status).CurrentValue = status;
        await _db.SaveChangesAsync();
        var query = new RecentJoinedEventQuery(_db);

        Assert.Empty((await query.ListAsync(_runnerId, Today, 1, 20)).Items);
        Assert.Null(await query.GetAsync(_runnerId, race.Id, Today));
    }

    [Fact]
    public async Task RecentEvents_MultipleDistances_ReturnsOneEvent_AndPaginates()
    {
        var race = await AddEvent(Today);
        _db.Registrations.Add(Registration(race.Id, RegistrationStatus.Finished, _runnerId));
        var older = await AddEvent(Today.AddDays(-1));
        await _db.SaveChangesAsync();
        var query = new RecentJoinedEventQuery(_db);

        var page1 = await query.ListAsync(_runnerId, Today, 1, 1);
        var page2 = await query.ListAsync(_runnerId, Today, 2, 1);

        Assert.Equal(2, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(race.Id, Assert.Single(page1.Items).Id);
        Assert.Equal(older.Id, Assert.Single(page2.Items).Id);
    }

    [Fact]
    public async Task RecentEvents_FinishedRegistration_IncludedEvenWhenEventDateIsAfterToday()
    {
        var finished = await AddEvent(Today.AddMonths(6), RegistrationStatus.Finished);
        await AddEvent(Today.AddMonths(6), RegistrationStatus.Confirmed);
        await _db.SaveChangesAsync();

        var query = new RecentJoinedEventQuery(_db);
        var result = await query.ListAsync(_runnerId, Today, 1, 20);

        Assert.Equal(finished.Id, Assert.Single(result.Items).Id);
        Assert.NotNull(await query.GetAsync(_runnerId, finished.Id, Today));
    }

    [Fact]
    public async Task RecentEvents_MonthEnd_UsesCalendarMonthInsteadOfThirtyDays()
    {
        var today = new DateOnly(2026, 3, 31);
        var boundary = await AddEvent(new(2026, 2, 28));
        await AddEvent(new(2026, 2, 27));
        await _db.SaveChangesAsync();

        var result = await new RecentJoinedEventQuery(_db).ListAsync(_runnerId, today, 1, 20);

        Assert.Equal(boundary.Id, Assert.Single(result.Items).Id);
    }

    private async Task<RaceEvent> AddEvent(DateOnly date,
        RegistrationStatus registrationStatus = RegistrationStatus.Confirmed, Guid? runnerId = null)
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Test Run", "Hanoi", date,
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@test.vn", "0900000000"), 500);
        _db.Entry(race).Property(x => x.Status).CurrentValue = RaceEventStatus.Completed;
        await _db.RaceEvents.AddAsync(race);
        await _db.Registrations.AddAsync(Registration(race.Id, registrationStatus, runnerId ?? _runnerId));
        return race;
    }

    private EventRegistration Registration(Guid eventId, RegistrationStatus status, Guid runnerId)
    {
        var registration = EventRegistration.Create(eventId, Guid.NewGuid(), runnerId,
            "Runner", "runner@test.vn", "0900000000", null, null, null, null, null,
            null, null, null, null, null, null, "[]", null, null, true);
        _db.Entry(registration).Property(x => x.Status).CurrentValue = status;
        return registration;
    }
}
