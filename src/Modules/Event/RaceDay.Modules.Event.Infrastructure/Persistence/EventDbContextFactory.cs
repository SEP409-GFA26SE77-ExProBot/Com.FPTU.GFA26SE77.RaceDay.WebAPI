using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RaceDay.Modules.Event.Infrastructure.Persistence;

/// <summary>
/// Design-time only. Builds <see cref="EventDbContext"/> without the API host, seeder,
/// or <c>.env</c>. The placeholder connection is never opened by <c>migrations add</c>
/// or <c>migrations script</c>. Port 1 fails closed if a tool tries to connect.
/// </summary>
public sealed class EventDbContextFactory : IDesignTimeDbContextFactory<EventDbContext>
{
    public EventDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EventDbContext>()
            .UseNpgsql(
                "Host=127.0.0.1;Port=1;Database=event_ef_design_time;Username=ef_design;Password=ef_design",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "event"))
            .Options;
        return new EventDbContext(options);
    }
}
