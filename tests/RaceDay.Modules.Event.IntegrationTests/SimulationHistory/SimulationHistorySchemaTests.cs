using Npgsql;
using NpgsqlTypes;

namespace RaceDay.Modules.Event.IntegrationTests.SimulationHistory;

/// <summary>
/// Schema-level PostgreSQL tests for Simulation History. PREPARED for Phase 3.2C.2.
/// These are not Phase 3.3 business Commit tests.
/// </summary>
public sealed class SimulationHistorySchemaTests : IAsyncLifetime
{
    private SimulationHistoryPostgresFixture? _fixture;

    public async Task InitializeAsync()
    {
        if (!SimulationHistoryPostgresGuard.TryValidateOptIn(out _))
        {
            return;
        }

        _fixture = new SimulationHistoryPostgresFixture();
        await _fixture.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        if (_fixture is not null)
        {
            await _fixture.DisposeAsync();
        }
    }

    [HistoryDatabaseFact]
    public async Task IT01_Apply_history_migration_from_previous_event_migration()
    {
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.PreviousMigration);
        await using (var connection = await Fixture.OpenVerifiedConnectionAsync())
        {
            Assert.False(await TableExistsAsync(connection, "simulation_run_results"));
            Assert.False(await TableExistsAsync(connection, "simulation_run_checkpoint_history"));
        }

        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await using (var connection = await Fixture.OpenVerifiedConnectionAsync())
        {
            Assert.True(await TableExistsAsync(connection, "simulation_run_results"));
            Assert.True(await TableExistsAsync(connection, "simulation_run_checkpoint_history"));
        }
    }

    [HistoryDatabaseFact]
    public async Task IT02_Verify_postgresql_schema_objects()
    {
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();

        Assert.Equal(25, await CountColumnsAsync(connection, "simulation_run_results"));
        Assert.Equal(11, await CountColumnsAsync(connection, "simulation_run_checkpoint_history"));
        Assert.Equal("uuid", await ColumnTypeAsync(connection, "simulation_run_results", "Id"));
        Assert.Equal("bigint", await ColumnTypeAsync(connection, "simulation_run_results", "ResultSeconds"));
        Assert.Equal("bigint", await ColumnTypeAsync(connection, "simulation_run_results", "FinishSimMicroseconds"));
        Assert.Equal("double precision", await ColumnTypeAsync(connection, "simulation_run_results", "DistanceKm"));
        Assert.Equal("timestamp with time zone", await ColumnTypeAsync(connection, "simulation_run_results", "FinishedAtUtc"));
        Assert.Equal("NO", await ColumnNullableAsync(connection, "simulation_run_results", "Status"));
        Assert.Equal("YES", await ColumnNullableAsync(connection, "simulation_run_results", "SupersededByResultId"));
        Assert.Equal("YES", await ColumnNullableAsync(connection, "simulation_run_checkpoint_history", "EventCheckpointId"));
        Assert.Contains("Active", await ColumnDefaultAsync(connection, "simulation_run_results", "Status") ?? string.Empty);

        Assert.True(await ConstraintExistsAsync(connection, "PK_simulation_run_results"));
        Assert.True(await ConstraintExistsAsync(connection, "PK_simulation_run_checkpoint_history"));
        Assert.True(await ConstraintExistsAsync(connection, "FK_sim_run_cp_hist_result"));
        Assert.Equal("RESTRICT", await ForeignKeyDeleteRuleAsync(connection, "FK_sim_run_cp_hist_result"));

        foreach (var index in new[]
                 {
                     "UX_simulation_run_results_run_reg",
                     "UX_simulation_run_results_active_reg",
                     "UX_sim_run_cp_hist_result_extid",
                     "UX_sim_run_cp_hist_result_seq",
                     "IX_simulation_run_results_reg_committed",
                     "IX_simulation_run_results_evt_dist_cmt"
                 })
        {
            Assert.True(await IndexExistsAsync(connection, index), index);
        }

        var activeDef = await IndexDefAsync(connection, "UX_simulation_run_results_active_reg");
        Assert.Contains("UNIQUE", activeDef, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Status", activeDef, StringComparison.Ordinal);
        Assert.Contains("Active", activeDef, StringComparison.Ordinal);

        Assert.Equal(15, await CountHistoryChecksAsync(connection));
    }

    [HistoryDatabaseFact]
    public async Task IT03_Insert_valid_result_and_checkpoint_details()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid());
        await InsertCheckpointAsync(connection, resultId, "start", 0, 0, "Start", 0);
        await InsertCheckpointAsync(connection, resultId, "finish", 1, 5_000_000, "Finish", 5);
        Assert.Equal(1, await CountAsync(connection, "simulation_run_results"));
        Assert.Equal(2, await CountAsync(connection, "simulation_run_checkpoint_history"));
    }

    [HistoryDatabaseFact]
    public async Task IT04_Multiple_registrations_in_the_same_run()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var runId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, Guid.NewGuid(), runId, Guid.NewGuid());
        await InsertActiveResultAsync(connection, Guid.NewGuid(), runId, Guid.NewGuid());
        Assert.Equal(2, await CountAsync(connection, "simulation_run_results"));
    }

    [HistoryDatabaseFact]
    public async Task IT05_Reject_duplicate_run_and_registration()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var runId = Guid.NewGuid();
        var registrationId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, Guid.NewGuid(), runId, registrationId);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertActiveResultAsync(connection, Guid.NewGuid(), runId, registrationId));
        Assert.Equal("23505", ex.SqlState);
        Assert.Equal("UX_simulation_run_results_run_reg", ex.ConstraintName);
    }

    [HistoryDatabaseFact]
    public async Task IT06_Reject_two_active_results_for_one_registration()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var registrationId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), registrationId);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertActiveResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), registrationId));
        Assert.Equal("23505", ex.SqlState);
        Assert.Equal("UX_simulation_run_results_active_reg", ex.ConstraintName);
    }

    [HistoryDatabaseFact]
    public async Task IT07_Invalidate_run_a_then_insert_active_run_b()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var registrationId = Guid.NewGuid();
        var runA = Guid.NewGuid();
        await InsertActiveResultAsync(connection, runA, Guid.NewGuid(), registrationId);
        await InvalidateAsync(connection, runA);
        await InsertActiveResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), registrationId);
        Assert.Equal(2, await CountAsync(connection, "simulation_run_results"));
    }

    [HistoryDatabaseFact]
    public async Task IT08_Supersede_run_a_then_insert_active_run_b()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var registrationId = Guid.NewGuid();
        var runA = Guid.NewGuid();
        var runB = Guid.NewGuid();
        await InsertActiveResultAsync(connection, runA, Guid.NewGuid(), registrationId);
        await InsertSupersededPlaceholderAsync(connection, runA, runB);
        await InsertActiveResultAsync(connection, runB, Guid.NewGuid(), registrationId);
        Assert.Equal(2, await CountAsync(connection, "simulation_run_results"));
    }

    [HistoryDatabaseFact]
    public async Task IT09_Reject_duplicate_checkpoint_external_id()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid());
        await InsertCheckpointAsync(connection, resultId, "cp1", 0, 1_000, "CP1", 1);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertCheckpointAsync(connection, resultId, "cp1", 1, 2_000, "CP1b", 2));
        Assert.Equal("23505", ex.SqlState);
        Assert.Equal("UX_sim_run_cp_hist_result_extid", ex.ConstraintName);
    }

    [HistoryDatabaseFact]
    public async Task IT10_Reject_duplicate_sequence()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid());
        await InsertCheckpointAsync(connection, resultId, "cp1", 0, 1_000, "CP1", 1);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertCheckpointAsync(connection, resultId, "cp2", 0, 2_000, "CP2", 2));
        Assert.Equal("23505", ex.SqlState);
        Assert.Equal("UX_sim_run_cp_hist_result_seq", ex.ConstraintName);
    }

    [HistoryDatabaseFact]
    public async Task IT11_Reject_invalid_lifecycle_metadata_and_status()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();

        var activeWithInvalidation = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Active",
                invalidatedAt: DateTime.UtcNow));
        Assert.Equal("23514", activeWithInvalidation.SqlState);

        var badStatus = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Draft"));
        Assert.Equal("23514", badStatus.SqlState);
        Assert.Equal("CK_simulation_run_results_Status", badStatus.ConstraintName);

        var invalidatedMissingTime = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Invalidated"));
        Assert.Equal("23514", invalidatedMissingTime.SqlState);
    }

    [HistoryDatabaseFact]
    public async Task IT12_Foreign_key_restrict_blocks_parent_delete()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid());
        await InsertCheckpointAsync(connection, resultId, "start", 0, 0, "Start", 0);

        var missingParent = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertCheckpointAsync(connection, Guid.NewGuid(), "start", 0, 0, "Start", 0));
        Assert.Equal("23503", missingParent.SqlState);
        Assert.Equal("FK_sim_run_cp_hist_result", missingParent.ConstraintName);

        var restrict = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(connection, """DELETE FROM event.simulation_run_results WHERE "Id" = @id""", ("id", resultId)));
        Assert.Contains(restrict.SqlState, new[] { "23001", "23503" });
    }

    [HistoryDatabaseFact]
    public async Task IT13_Utc_timestamps_and_microsecond_precision()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        var start = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid(), start, start.AddSeconds(10));
        await InsertCheckpointAsync(connection, resultId, "finish", 1, 10_000_001, "Finish", 5, start.AddSeconds(10).AddTicks(10));

        await using var cmd = new NpgsqlCommand(
            """
            SELECT "FinishSimMicroseconds", "PassedAtUtc"
            FROM event.simulation_run_checkpoint_history
            WHERE "SimulationRunResultId" = @id
            """,
            connection);
        cmd.Parameters.AddWithValue("id", resultId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(10_000_001L, reader.GetInt64(0));
        var passed = reader.GetDateTime(1);
        Assert.Equal(DateTimeKind.Utc, passed.Kind);
    }

    [HistoryDatabaseFact]
    public async Task IT14_Concurrent_active_inserts_allow_only_one_winner()
    {
        await ReadyAsync();
        var registrationId = Guid.NewGuid();
        var first = InsertActiveOnNewConnectionAsync(registrationId, Guid.NewGuid());
        var second = InsertActiveOnNewConnectionAsync(registrationId, Guid.NewGuid());
        var results = await Task.WhenAll(Wrap(first), Wrap(second));
        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal(1, results.Count(r => r.SqlState == "23505"));

        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM event.simulation_run_results
            WHERE "RegistrationId" = @registrationId AND "Status" = 'Active'
            """,
            connection);
        cmd.Parameters.AddWithValue("registrationId", registrationId);
        Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [HistoryDatabaseFact]
    public async Task IT15_Rollback_transaction_when_detail_insert_fails()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var resultId = Guid.NewGuid();
        await using (var tx = await connection.BeginTransactionAsync())
        {
            await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid(), tx: tx);
            await InsertCheckpointAsync(connection, resultId, "start", 0, 0, "Start", 0, tx: tx);
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertCheckpointAsync(connection, resultId, "start", 1, 1, "Start", 0, tx: tx));
            Assert.Equal("23505", ex.SqlState);
            await tx.RollbackAsync();
        }

        Assert.Equal(0, await CountAsync(connection, "simulation_run_results"));
        Assert.Equal(0, await CountAsync(connection, "simulation_run_checkpoint_history"));
    }

    [HistoryDatabaseFact]
    public async Task IT16_Apply_migration_down_on_isolated_database()
    {
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.PreviousMigration);
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        Assert.False(await TableExistsAsync(connection, "simulation_run_results"));
        Assert.False(await TableExistsAsync(connection, "simulation_run_checkpoint_history"));
    }

    [HistoryDatabaseFact]
    public async Task IT17_Existing_schema_unchanged_after_rollback()
    {
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.PreviousMigration);
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var before = await ListEventTablesAsync(connection);
        Assert.Contains("event_registrations", before);
        Assert.DoesNotContain("simulation_run_results", before);

        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.PreviousMigration);

        var after = await ListEventTablesAsync(connection);
        Assert.Equal(before, after);
        Assert.True(await TableExistsAsync(connection, "event_registrations"));
        Assert.True(await TableExistsAsync(connection, "event_registration_checkpoint_passages"));
    }

    [HistoryDatabaseFact]
    public async Task IT18_Reapply_history_migration_up()
    {
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.PreviousMigration);
        await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        Assert.True(await TableExistsAsync(connection, "simulation_run_results"));
        Assert.True(await TableExistsAsync(connection, "simulation_run_checkpoint_history"));
    }

    [HistoryDatabaseFact]
    public async Task IT19_Reject_negative_elapsed_km_counts_and_finish_before_start()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var start = new DateTime(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);

        var negativeSeconds = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Active",
                resultSeconds: -1, start: start, finish: start.AddSeconds(1)));
        Assert.Equal("CK_simulation_run_results_ResultSeconds", negativeSeconds.ConstraintName);

        var expectedTooSmall = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Active",
                expectedCount: 1, start: start, finish: start.AddSeconds(1)));
        Assert.Equal("CK_simulation_run_results_ExpectedCpCount", expectedTooSmall.ConstraintName);

        var finishBeforeStart = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawResultAsync(connection, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Active",
                start: start, finish: start.AddSeconds(-1)));
        Assert.Equal("CK_simulation_run_results_FinishAfterStart", finishBeforeStart.ConstraintName);

        var resultId = Guid.NewGuid();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), Guid.NewGuid());
        var negativeKm = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertCheckpointAsync(connection, resultId, "cp", 0, 1, "CP", -0.1));
        Assert.Equal("CK_sim_run_cp_hist_CheckpointKm", negativeKm.ConstraintName);
        var negativeMicros = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertCheckpointAsync(connection, resultId, "cp", 0, -1, "CP", 1));
        Assert.Equal("CK_sim_run_cp_hist_SimMicroseconds", negativeMicros.ConstraintName);
    }

    [HistoryDatabaseFact]
    public async Task IT20_Multiple_inactive_histories_coexist_with_one_active()
    {
        await ReadyAsync();
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        var registrationId = Guid.NewGuid();
        var invalidated = Guid.NewGuid();
        var superseded = Guid.NewGuid();
        var active = Guid.NewGuid();
        await InsertActiveResultAsync(connection, invalidated, Guid.NewGuid(), registrationId);
        await InvalidateAsync(connection, invalidated);
        await InsertActiveResultAsync(connection, superseded, Guid.NewGuid(), registrationId);
        await InsertSupersededPlaceholderAsync(connection, superseded, active);
        await InsertActiveResultAsync(connection, active, Guid.NewGuid(), registrationId);

        await using var cmd = new NpgsqlCommand(
            """
            SELECT "Status", COUNT(*)
            FROM event.simulation_run_results
            WHERE "RegistrationId" = @registrationId
            GROUP BY "Status"
            ORDER BY "Status"
            """,
            connection);
        cmd.Parameters.AddWithValue("registrationId", registrationId);
        var rows = new List<(string Status, long Count)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetString(0), reader.GetInt64(1)));
        }

        Assert.Contains(rows, r => r.Status == "Active" && r.Count == 1);
        Assert.Contains(rows, r => r.Status == "Invalidated" && r.Count == 1);
        Assert.Contains(rows, r => r.Status == "Superseded" && r.Count == 1);
    }

    private SimulationHistoryPostgresFixture Fixture
        => _fixture ?? throw new InvalidOperationException("History fixture was not initialized.");

    private async Task ReadyAsync()
        => await Fixture.MigrateToAsync(SimulationHistoryPostgresFixture.HistoryMigration);

    private async Task InsertActiveOnNewConnectionAsync(Guid registrationId, Guid resultId)
    {
        await using var connection = await Fixture.OpenVerifiedConnectionAsync();
        await InsertActiveResultAsync(connection, resultId, Guid.NewGuid(), registrationId);
    }

    private static async Task<(bool Success, string? SqlState)> Wrap(Task task)
    {
        try
        {
            await task;
            return (true, null);
        }
        catch (PostgresException ex)
        {
            return (false, ex.SqlState);
        }
    }

    private static async Task InsertActiveResultAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid runId,
        Guid registrationId,
        DateTime? start = null,
        DateTime? finish = null,
        NpgsqlTransaction? tx = null)
    {
        var official = start ?? new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
        await InsertRawResultAsync(
            connection, id, runId, registrationId, "Active",
            start: official, finish: finish ?? official.AddSeconds(30), tx: tx);
    }

    private static async Task InsertRawResultAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid runId,
        Guid registrationId,
        string status,
        DateTime? invalidatedAt = null,
        long resultSeconds = 30,
        int expectedCount = 2,
        DateTime? start = null,
        DateTime? finish = null,
        NpgsqlTransaction? tx = null)
    {
        var official = start ?? new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO event.simulation_run_results (
                "Id", "RunId", "EventId", "DistanceId", "RegistrationId",
                "BibNumber", "RunnerName", "DistanceKm", "ResultSeconds", "FinishSimMicroseconds",
                "OfficialStartAtUtc", "FinishedAtUtc", "CommittedAtUtc", "CommittedByUserId",
                "Seed", "ExpectedCheckpointCount", "RecordedCheckpointCount", "Status",
                "InvalidatedAtUtc", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES (
                @id, @runId, @eventId, @distanceId, @registrationId,
                'BIB1', 'Runner', 5, @resultSeconds, 30000000,
                @start, @finish, @committed, @actor,
                1, @expected, 2, @status,
                @invalidatedAt, @committed, @committed)
            """,
            connection,
            tx);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("runId", runId);
        cmd.Parameters.AddWithValue("eventId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("distanceId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("registrationId", registrationId);
        cmd.Parameters.AddWithValue("resultSeconds", resultSeconds);
        cmd.Parameters.AddWithValue("start", official);
        cmd.Parameters.AddWithValue("finish", finish ?? official.AddSeconds(30));
        cmd.Parameters.AddWithValue("committed", DateTime.UtcNow);
        cmd.Parameters.AddWithValue("actor", Guid.NewGuid());
        cmd.Parameters.AddWithValue("expected", expectedCount);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.Add(new NpgsqlParameter("invalidatedAt", NpgsqlDbType.TimestampTz)
        {
            Value = invalidatedAt.HasValue ? invalidatedAt.Value : DBNull.Value
        });
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task InvalidateAsync(NpgsqlConnection connection, Guid id)
    {
        await ExecuteAsync(
            connection,
            """
            UPDATE event.simulation_run_results
            SET "Status" = 'Invalidated',
                "InvalidatedAtUtc" = @now,
                "UpdatedAtUtc" = @now
            WHERE "Id" = @id
            """,
            ("now", DateTime.UtcNow),
            ("id", id));
    }

    private static async Task InsertSupersededPlaceholderAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid supersededBy)
    {
        await ExecuteAsync(
            connection,
            """
            UPDATE event.simulation_run_results
            SET "Status" = 'Superseded',
                "SupersededAtUtc" = @now,
                "SupersededByResultId" = @by,
                "UpdatedAtUtc" = @now
            WHERE "Id" = @id
            """,
            ("now", DateTime.UtcNow),
            ("by", supersededBy),
            ("id", id));
    }

    private static async Task InsertCheckpointAsync(
        NpgsqlConnection connection,
        Guid resultId,
        string externalId,
        int sequence,
        long micros,
        string name,
        double km,
        DateTime? passedAt = null,
        NpgsqlTransaction? tx = null)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO event.simulation_run_checkpoint_history (
                "Id", "SimulationRunResultId", "CheckpointExternalId", "EventCheckpointId",
                "CheckpointName", "CheckpointType", "CheckpointKm", "Sequence",
                "SimMicroseconds", "PassedAtUtc", "CreatedAtUtc")
            VALUES (
                @id, @resultId, @externalId, NULL,
                @name, @type, @km, @sequence,
                @micros, @passed, @created)
            """,
            connection,
            tx);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("resultId", resultId);
        cmd.Parameters.AddWithValue("externalId", externalId);
        cmd.Parameters.AddWithValue("name", name);
        cmd.Parameters.AddWithValue("type", sequence == 0 ? "Start" : "Finish");
        cmd.Parameters.AddWithValue("km", km);
        cmd.Parameters.AddWithValue("sequence", sequence);
        cmd.Parameters.AddWithValue("micros", micros);
        cmd.Parameters.AddWithValue("passed", passedAt ?? DateTime.UtcNow);
        cmd.Parameters.AddWithValue("created", DateTime.UtcNow);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<bool> TableExistsAsync(NpgsqlConnection connection, string table)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = 'event' AND table_name = @table)
            """,
            connection);
        cmd.Parameters.AddWithValue("table", table);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<int> CountColumnsAsync(NpgsqlConnection connection, string table)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = 'event' AND table_name = @table
            """,
            connection);
        cmd.Parameters.AddWithValue("table", table);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<string> ColumnTypeAsync(NpgsqlConnection connection, string table, string column)
        => await ColumnFieldAsync(connection, table, column, "data_type");

    private static async Task<string> ColumnNullableAsync(NpgsqlConnection connection, string table, string column)
        => await ColumnFieldAsync(connection, table, column, "is_nullable");

    private static async Task<string?> ColumnDefaultAsync(NpgsqlConnection connection, string table, string column)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT column_default FROM information_schema.columns
            WHERE table_schema = 'event' AND table_name = @table AND column_name = @column
            """,
            connection);
        cmd.Parameters.AddWithValue("table", table);
        cmd.Parameters.AddWithValue("column", column);
        return (await cmd.ExecuteScalarAsync()) as string;
    }

    private static async Task<string> ColumnFieldAsync(
        NpgsqlConnection connection, string table, string column, string field)
    {
        await using var cmd = new NpgsqlCommand(
            $"""
            SELECT {field} FROM information_schema.columns
            WHERE table_schema = 'event' AND table_name = @table AND column_name = @column
            """,
            connection);
        cmd.Parameters.AddWithValue("table", table);
        cmd.Parameters.AddWithValue("column", column);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<bool> ConstraintExistsAsync(NpgsqlConnection connection, string name)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_constraint c
                JOIN pg_namespace n ON n.oid = c.connamespace
                WHERE n.nspname = 'event' AND c.conname = @name)
            """,
            connection);
        cmd.Parameters.AddWithValue("name", name);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<string> ForeignKeyDeleteRuleAsync(NpgsqlConnection connection, string name)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT rc.delete_rule
            FROM information_schema.referential_constraints rc
            WHERE rc.constraint_schema = 'event' AND rc.constraint_name = @name
            """,
            connection);
        cmd.Parameters.AddWithValue("name", name);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<bool> IndexExistsAsync(NpgsqlConnection connection, string name)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_indexes
                WHERE schemaname = 'event' AND indexname = @name)
            """,
            connection);
        cmd.Parameters.AddWithValue("name", name);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<string> IndexDefAsync(NpgsqlConnection connection, string name)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT indexdef FROM pg_indexes
            WHERE schemaname = 'event' AND indexname = @name
            """,
            connection);
        cmd.Parameters.AddWithValue("name", name);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<int> CountHistoryChecksAsync(NpgsqlConnection connection)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*)
            FROM pg_constraint c
            JOIN pg_class t ON t.oid = c.conrelid
            JOIN pg_namespace n ON n.oid = t.relnamespace
            WHERE n.nspname = 'event'
              AND t.relname IN ('simulation_run_results', 'simulation_run_checkpoint_history')
              AND c.contype = 'c'
            """,
            connection);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM event.\"{table}\"", connection);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<List<string>> ListEventTablesAsync(NpgsqlConnection connection)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT table_name FROM information_schema.tables
            WHERE table_schema = 'event'
            ORDER BY table_name
            """,
            connection);
        var names = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
