using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.IntegrationTests;

public sealed class KitSupportPersistenceTests
{
    [Fact]
    public async Task Two_desks_cannot_overwrite_the_resolution_and_original_photo()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options;
        await using var seed = new EventDbContext(options);
        await using var schema = connection.CreateCommand();
        schema.CommandText = seed.Database.GenerateCreateScript().Replace("::jsonb", "", StringComparison.Ordinal);
        await schema.ExecuteNonQueryAsync();
        var now = DateTime.UtcNow;
        var staffId = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(staffId, "Kit support", "Da Nang", DateOnly.FromDateTime(now),
            new GeoPoint(16, 108), OrganizerInfo.Create("Organizer", "org@test.vn", "0900000000"), 50);
        var distance = EventDistance.Create(race.Id, "10K", 10, 50, 0);
        race.ReplaceDistances([distance]);
        var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Runner", "runner@test.vn",
            "0900000000", null, "Male", null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm("0010");
        reg.CheckIn(staffId);
        reg.ConfirmKitCollected(staffId, now);
        var originalPhoto = Guid.NewGuid();
        reg.AttachKitPhoto(originalPhoto, now.AddDays(30));
        reg.ReportKitNotReceived(reg.RunnerUserId!.Value, "Thiếu áo", now);
        seed.AddRange(race, reg);
        await seed.SaveChangesAsync();

        await using var deskA = new EventDbContext(options);
        await using var deskB = new EventDbContext(options);
        var a = await deskA.Registrations.SingleAsync(r => r.Id == reg.Id);
        var b = await deskB.Registrations.SingleAsync(r => r.Id == reg.Id);
        a.ResolveKitSupport(staffId, "verified", "Đã đối chiếu", now.AddMinutes(1), resolvedByName: "Staff A");
        b.ResolveKitSupport(Guid.NewGuid(), "other", "Ghi đè", now.AddMinutes(2), resolvedByName: "Staff B");
        await deskA.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => deskB.SaveChangesAsync());
        await using var verify = new EventDbContext(options);
        var saved = await verify.Registrations.SingleAsync(r => r.Id == reg.Id);
        Assert.Equal("verified", saved.KitSupportOutcome);
        Assert.Equal("Staff A", saved.KitSupportResolvedByName);
        Assert.Equal(staffId, saved.KitSupportResolvedByUserId);
        Assert.Equal(originalPhoto, saved.KitPhotoKey);
        Assert.Equal(now, saved.KitCollectedAtUtc);
    }
}
