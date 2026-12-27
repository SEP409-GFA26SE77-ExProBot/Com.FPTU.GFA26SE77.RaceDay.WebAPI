namespace RaceDay.Modules.Event.IntegrationTests.SimulationHistory;

/// <summary>
/// PostgreSQL History tests stay skipped unless the developer opts in.
/// Does not read .env, appsettings, or ConnectionStrings__Postgres.
/// </summary>
public sealed class HistoryDatabaseFactAttribute : FactAttribute
{
    public HistoryDatabaseFactAttribute()
    {
        if (!SimulationHistoryPostgresGuard.TryValidateOptIn(out var reason))
        {
            Skip = reason;
        }
    }
}
