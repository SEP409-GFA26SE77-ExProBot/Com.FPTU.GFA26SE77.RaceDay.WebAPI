using Npgsql;

namespace RaceDay.Modules.Event.IntegrationTests.SimulationHistory;

/// <summary>
/// Fail-closed isolation checks for Phase 3.2C.2. String checks run before any connection.
/// Live checks run only after a connection to the candidate server.
/// </summary>
public static class SimulationHistoryPostgresGuard
{
    public const string OptInVariable = "RACEDAY_SIM_HISTORY_IT";
    public const string ConnectionVariable = "RACEDAY_SIM_HISTORY_TEST_POSTGRES";
    public const string DatabasePrefix = "raceday_sim_history_it_";

    private static readonly string[] ForbiddenHostTokens =
    [
        "supabase", "neon.tech", "amazonaws", "azure", "railway", "render.com",
        "pooler", "rds.", "cloudsql", "elephantsql", "cockroach"
    ];

    public static bool TryValidateOptIn(out string reason)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptInVariable), "1", StringComparison.Ordinal))
        {
            reason = $"Set {OptInVariable}=1 and {ConnectionVariable} to an isolated local PostgreSQL admin connection.";
            return false;
        }

        var raw = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(raw))
        {
            reason = $"{ConnectionVariable} is required. Do not reuse runtime, .env, shared, or Supabase connections.";
            return false;
        }

        return TryValidateAdminConnectionString(raw, out reason);
    }

    public static bool TryValidateAdminConnectionString(string connectionString, out string reason)
    {
        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex)
        {
            reason = "Test connection string is invalid: " + ex.Message;
            return false;
        }

        var host = builder.Host ?? string.Empty;
        if (!IsLocalHost(host))
        {
            reason = "History integration tests accept only localhost / 127.0.0.1 / ::1.";
            return false;
        }

        var haystack = (host + " " + connectionString).ToLowerInvariant();
        if (ForbiddenHostTokens.Any(token => haystack.Contains(token, StringComparison.Ordinal)))
        {
            reason = "History integration tests refuse shared, cloud, or pooler hosts.";
            return false;
        }

        if (builder.Database is { Length: > 0 } database
            && database.StartsWith(DatabasePrefix, StringComparison.Ordinal))
        {
            reason = $"{ConnectionVariable} must be an admin connection, not the disposable test database itself.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static async Task AssertLiveTargetIsIsolatedAsync(
        NpgsqlConnection connection,
        string expectedDatabase,
        CancellationToken cancellationToken = default)
    {
        if (!expectedDatabase.StartsWith(DatabasePrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Refusing to write: database name is not an isolated History test database.");
        }

        await using var cmd = new NpgsqlCommand(
            """
            SELECT current_database(), inet_server_addr()::text, current_setting('port')
            """,
            connection);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("Could not verify the live PostgreSQL target.");
        }

        var liveDatabase = reader.GetString(0);
        if (!string.Equals(liveDatabase, expectedDatabase, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Refusing to write: connected database '{liveDatabase}' is not '{expectedDatabase}'.");
        }
    }

    public static bool IsLocalHost(string host)
        => host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
           || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
           || host.Equals("::1", StringComparison.OrdinalIgnoreCase);
}
