using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Persistence;

public class RfidAssignmentUniqueIndexTests
{
    [Fact]
    public void Model_has_unique_indexes_for_tag_and_registration_inside_one_event()
    {
        using var db = new RaceMonitoringDbContext(Options());
        var indexes = db.Model.FindEntityType(typeof(RfidTagAssignment))!
            .GetIndexes()
            .Where(index => index.IsUnique)
            .Select(index => index.GetDatabaseName())
            .ToArray();

        Assert.Contains(RfidTagAssignmentConfiguration.TagIndex, indexes);
        Assert.Contains(RfidTagAssignmentConfiguration.RegistrationIndex, indexes);
    }

    [Theory]
    [InlineData(RfidTagAssignmentConfiguration.TagIndex)]
    [InlineData(RfidTagAssignmentConfiguration.RegistrationIndex)]
    public async Task Save_translates_the_unique_index_into_a_conflict_and_drops_the_new_row(string index)
    {
        var options = new DbContextOptionsBuilder<RaceMonitoringDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=raceday_assignment_index;Username=none;Password=none")
            .AddInterceptors(new UniqueIndexInterceptor(index))
            .Options;
        await using var db = new RaceMonitoringDbContext(options);
        db.RfidTagAssignments.Add(RfidTagAssignment.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "E20011112222333344445555",
            Guid.NewGuid(),
            DateTime.UtcNow));

        var conflict = await Assert.ThrowsAsync<RfidConflictException>(() =>
            new RaceMonitoringUnitOfWork(db).SaveChangesAsync());
        Assert.Contains("đã được gán", conflict.Message);
        Assert.DoesNotContain(
            db.ChangeTracker.Entries<RfidTagAssignment>(),
            entry => entry.State == EntityState.Added);
    }

    private static DbContextOptions<RaceMonitoringDbContext> Options() =>
        new DbContextOptionsBuilder<RaceMonitoringDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=raceday_assignment_model;Username=none;Password=none")
            .Options;

    private sealed class UniqueIndexInterceptor(string index) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
            => throw new DbUpdateException(
                "duplicate key",
                new Exception($"duplicate key value violates unique constraint \"{index}\""));
    }
}
