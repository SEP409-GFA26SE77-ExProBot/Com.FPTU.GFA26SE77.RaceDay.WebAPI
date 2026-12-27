using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.IntegrationTests.SimulationHistory;

/// <summary>
/// Creates one disposable local database per test class instance.
/// Never reads runtime connection strings. Never drops a database that failed isolation checks.
/// </summary>
public sealed class SimulationHistoryPostgresFixture : IAsyncLifetime
{
    public const string PreviousMigration = "20261218120702_AddStaffDistance";
    public const string HistoryMigration = "20261223030607_AddSimulationRunHistory";

    private string? _adminConnectionString;
    private string? _databaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        if (!SimulationHistoryPostgresGuard.TryValidateOptIn(out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var adminBuilder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(SimulationHistoryPostgresGuard.ConnectionVariable)!)
        {
            Pooling = false
        };
        if (string.IsNullOrWhiteSpace(adminBuilder.Database))
        {
            adminBuilder.Database = "postgres";
        }

        _adminConnectionString = adminBuilder.ConnectionString;
        _databaseName = SimulationHistoryPostgresGuard.DatabasePrefix + Guid.NewGuid().ToString("N");

        await using (var admin = new NpgsqlConnection(_adminConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        ConnectionString = new NpgsqlConnectionStringBuilder(adminBuilder.ConnectionString)
        {
            Database = _databaseName,
            Pooling = false
        }.ConnectionString;

        await using var verify = new NpgsqlConnection(ConnectionString);
        await verify.OpenAsync();
        await SimulationHistoryPostgresGuard.AssertLiveTargetIsIsolatedAsync(verify, _databaseName);
    }

    public EventDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<EventDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "event"))
            .Options;
        return new EventDbContext(options);
    }

    public async Task MigrateToAsync(string? targetMigration)
    {
        await using var db = CreateDbContext();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(targetMigration);
    }

    public async Task<NpgsqlConnection> OpenVerifiedConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await SimulationHistoryPostgresGuard.AssertLiveTargetIsIsolatedAsync(connection, _databaseName!);
        return connection;
    }

    public async Task DisposeAsync()
    {
        if (_adminConnectionString is null || _databaseName is null)
        {
            return;
        }

        if (!_databaseName.StartsWith(SimulationHistoryPostgresGuard.DatabasePrefix, StringComparison.Ordinal))
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand(
            $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)",
            admin);
        await drop.ExecuteNonQueryAsync();
    }
}
