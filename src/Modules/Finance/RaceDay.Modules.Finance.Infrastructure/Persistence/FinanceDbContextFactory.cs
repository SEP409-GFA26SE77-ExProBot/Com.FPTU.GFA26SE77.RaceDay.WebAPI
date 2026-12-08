using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RaceDay.Modules.Finance.Infrastructure.Persistence;

public sealed class FinanceDbContextFactory : IDesignTimeDbContextFactory<FinanceDbContext>
{
    public FinanceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseNpgsql(
                Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
                    ?? "Host=localhost;Database=raceday;Username=postgres",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "finance"))
            .Options;
        return new FinanceDbContext(options);
    }
}
