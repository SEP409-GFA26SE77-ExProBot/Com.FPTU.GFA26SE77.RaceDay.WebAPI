namespace RaceDay.Modules.Event.IntegrationTests.SimulationHistory;

/// <summary>
/// Isolation-string checks. These tests never open a database connection.
/// </summary>
public sealed class SimulationHistoryGuardTests
{
    [Fact]
    public void Rejects_non_local_and_cloud_hosts_without_connecting()
    {
        Assert.False(SimulationHistoryPostgresGuard.TryValidateAdminConnectionString(
            "Host=db.supabase.co;Database=postgres;Username=postgres;Password=x", out _));
        Assert.False(SimulationHistoryPostgresGuard.TryValidateAdminConnectionString(
            "Host=example.neon.tech;Database=postgres;Username=postgres;Password=x", out _));
        Assert.False(SimulationHistoryPostgresGuard.TryValidateAdminConnectionString(
            "Host=10.0.0.8;Database=postgres;Username=postgres;Password=x", out _));
    }

    [Fact]
    public void Accepts_local_admin_connection_without_connecting()
    {
        Assert.True(SimulationHistoryPostgresGuard.TryValidateAdminConnectionString(
            "Host=127.0.0.1;Port=55432;Database=postgres;Username=postgres;Password=x", out var reason), reason);
    }

    [Fact]
    public void Opt_in_is_required_and_does_not_read_runtime_connection_variables()
    {
        var previousFlag = Environment.GetEnvironmentVariable(SimulationHistoryPostgresGuard.OptInVariable);
        var previousCs = Environment.GetEnvironmentVariable(SimulationHistoryPostgresGuard.ConnectionVariable);
        try
        {
            Environment.SetEnvironmentVariable(SimulationHistoryPostgresGuard.OptInVariable, null);
            Environment.SetEnvironmentVariable(SimulationHistoryPostgresGuard.ConnectionVariable, null);
            Assert.False(SimulationHistoryPostgresGuard.TryValidateOptIn(out var reason));
            Assert.Contains(SimulationHistoryPostgresGuard.OptInVariable, reason);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SimulationHistoryPostgresGuard.OptInVariable, previousFlag);
            Environment.SetEnvironmentVariable(SimulationHistoryPostgresGuard.ConnectionVariable, previousCs);
        }
    }
}
