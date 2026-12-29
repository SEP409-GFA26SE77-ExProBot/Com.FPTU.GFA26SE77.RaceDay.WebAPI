using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;

namespace RaceDay.Modules.Event.IntegrationTests;

public sealed class ChipFinishLeaderboardTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private static readonly DateTime Start = new(2026, 11, 30, 23, 0, 20, DateTimeKind.Utc);
    private Guid _registrationId;
    private Guid _eventId;
    private Guid _distanceId;
    private EventDbContext Db() => new(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(_connection).Options);

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var db = Db();
        // Production JSON defaults use PostgreSQL casts; SQLite accepts the JSON literal itself.
        var schema = db.Database.GenerateCreateScript()
            .Replace("'[]'::jsonb", "'[]'", StringComparison.Ordinal)
            .Replace("'{}'::jsonb", "'{}'", StringComparison.Ordinal)
            .Replace("{", "{{", StringComparison.Ordinal)
            .Replace("}", "}}", StringComparison.Ordinal);
        await db.Database.ExecuteSqlRawAsync(schema);
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "RFID race", "Da Nang", new DateOnly(2026, 12, 1),
            new GeoPoint(16, 108), OrganizerInfo.Create("Organizer", "org@test.vn", "0900000000"), 50);
        var distance = EventDistance.Create(race.Id, "10K", 10, 50, 0);
        race.ReplaceDistances([distance]);
        var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Runner", "runner@test.vn",
            "0900000000", null, "Male", null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm("0010");
        db.RaceEvents.Add(race);
        db.Registrations.Add(reg);
        await db.SaveChangesAsync();
        _eventId = race.Id;
        _distanceId = distance.Id;
        _registrationId = reg.Id;
    }

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    [Fact]
    public async Task Chip_finish_is_persisted_ranked_for_organizer_and_hidden_until_published()
    {
        await using (var db = Db())
        {
            await new RegistrationChipStartRecorder(db).RecordAsync(_registrationId, _eventId, Start);
        }
        await using (var db = Db())
        {
            Assert.True(await new RegistrationChipFinishRecorder(db)
                .RecordAsync(_registrationId, _eventId, Start, Start.AddSeconds(3600.5)));
        }

        await using var verify = Db();
        var query = new GetDistanceLeaderboardQueryHandler(new RaceEventRepository(verify), new EventRegistrationRepository(verify));
        var organizer = await query.Handle(new GetDistanceLeaderboardQuery(_eventId, _distanceId), default);
        var row = Assert.Single(organizer.Items);
        Assert.Equal("0010", row.Bib);
        Assert.Equal(1, row.Rank);
        Assert.Equal("01:00:00.50", row.TotalTime);
        Assert.Equal(Start, row.StartAtUtc);
        Assert.Equal(Start.AddSeconds(3600.5), row.FinishAtUtc);
        Assert.False(organizer.ResultsPublished);
        var publicBefore = await query.Handle(new GetDistanceLeaderboardQuery(_eventId, _distanceId, RequirePublished: true), default);
        Assert.Empty(publicBefore.Items);

        var distance = await verify.Distances.SingleAsync();
        distance.PublishResults(Start.AddHours(2));
        await verify.SaveChangesAsync();
        var publicAfter = await query.Handle(new GetDistanceLeaderboardQuery(_eventId, _distanceId, RequirePublished: true), default);
        Assert.Single(publicAfter.Items);
        Assert.Single(await verify.RegistrationTimeline.Where(t => t.Step == RegistrationTimelineSteps.Finished).ToListAsync());
    }

    [Fact]
    public async Task Missing_start_waits_then_replayed_finish_recovers_from_persisted_start()
    {
        await using (var db = Db())
        {
            Assert.False(await new RegistrationChipFinishRecorder(db)
                .RecordAsync(_registrationId, _eventId, null, Start.AddHours(1)));
            Assert.Null((await db.Registrations.SingleAsync()).ResultSeconds);
        }
        await using (var db = Db())
        {
            Assert.True(await new RegistrationChipFinishRecorder(db)
                .RecordAsync(_registrationId, _eventId, Start, Start.AddHours(1)));
        }
        await using (var db = Db())
        {
            Assert.False(await new RegistrationChipFinishRecorder(db)
                .RecordAsync(_registrationId, _eventId, Start, Start.AddHours(2)));
            var reg = await db.Registrations.SingleAsync();
            Assert.Equal(3600, reg.ResultSeconds);
            Assert.Equal(RaceStatus.Finished, reg.RaceStatus);
            Assert.Single(await db.RegistrationTimeline.Where(t => t.Step == RegistrationTimelineSteps.StartChip).ToListAsync());
            Assert.Single(await db.RegistrationTimeline.Where(t => t.Step == RegistrationTimelineSteps.Finished).ToListAsync());
        }
    }

    [Fact]
    public async Task Another_event_cannot_finish_registration()
    {
        await using var db = Db();
        Assert.False(await new RegistrationChipFinishRecorder(db)
            .RecordAsync(_registrationId, Guid.NewGuid(), Start, Start.AddHours(1)));
        Assert.Null((await db.Registrations.SingleAsync()).ResultSeconds);
    }
}
