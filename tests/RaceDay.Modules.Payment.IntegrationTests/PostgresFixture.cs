using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace RaceDay.Modules.Payment.IntegrationTests;

/// <summary>
/// Postgres thật cho test (advisory lock, partial unique index không chạy được trên SQLite/InMemory).
/// - Có biến môi trường <c>RACEDAY_TEST_POSTGRES</c> (vd. "Host=localhost;Username=postgres;Password=postgres")
///   → tạo database tạm trên server đó.
/// - Không có → chạy container postgres:16 qua Testcontainers (cần Docker, có sẵn trên GitHub Actions).
/// Database được migrate bằng migration thật của PaymentDbContext.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _adminConnectionString;
    private string? _databaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var fromEnv = Environment.GetEnvironmentVariable("RACEDAY_TEST_POSTGRES");
        string server;
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            server = fromEnv;
        }
        else
        {
            _container = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
            await _container.StartAsync();
            server = _container.GetConnectionString();
        }

        var admin = new NpgsqlConnectionStringBuilder(server) { Database = "postgres", Pooling = false };
        _adminConnectionString = admin.ConnectionString;
        _databaseName = $"raceday_payment_it_{Guid.NewGuid():N}";

        await using (var conn = new NpgsqlConnection(_adminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = _databaseName }.ConnectionString;

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql(ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "payment"))
            .Options;
        return new PaymentDbContext(options);
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            return;
        }

        if (_adminConnectionString is null || _databaseName is null)
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
