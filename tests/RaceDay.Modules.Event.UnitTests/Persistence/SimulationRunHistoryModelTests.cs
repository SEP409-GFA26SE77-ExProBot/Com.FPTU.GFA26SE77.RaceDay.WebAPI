using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.UnitTests.Persistence;

/// <summary>
/// EF model metadata for Simulation History. Uses the Npgsql provider so PostgreSQL
/// types, filters and CHECK SQL can be inspected. Does not open a database connection.
/// SQLite/InMemory are not used here and do not prove filtered unique indexes.
/// </summary>
public sealed class SimulationRunHistoryModelTests
{
    [Fact]
    public void Result_entity_maps_to_event_simulation_run_results()
    {
        using var db = CreateModelContext();
        var entity = RequireEntity<SimulationRunResult>(db);

        Assert.Equal("event", entity.GetSchema());
        Assert.Equal("simulation_run_results", entity.GetTableName());
        Assert.Equal(["Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Equal("PK_simulation_run_results", entity.FindPrimaryKey()!.GetName());
    }

    [Fact]
    public void Checkpoint_history_entity_maps_to_event_simulation_run_checkpoint_history()
    {
        using var db = CreateModelContext();
        var entity = RequireEntity<SimulationRunCheckpointHistory>(db);

        Assert.Equal("event", entity.GetSchema());
        Assert.Equal("simulation_run_checkpoint_history", entity.GetTableName());
        Assert.Equal(["Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Equal("PK_simulation_run_checkpoint_history", entity.FindPrimaryKey()!.GetName());
    }

    [Fact]
    public void Result_columns_match_approved_nullability_lengths_and_postgresql_types()
    {
        using var db = CreateModelContext();
        var entity = RequireEntity<SimulationRunResult>(db);

        AssertRequired(entity, "Id", typeof(Guid), "uuid");
        AssertRequired(entity, "RunId", typeof(Guid), "uuid");
        AssertRequired(entity, "EventId", typeof(Guid), "uuid");
        AssertRequired(entity, "DistanceId", typeof(Guid), "uuid");
        AssertRequired(entity, "RegistrationId", typeof(Guid), "uuid");
        AssertRequired(entity, "BibNumber", typeof(string), "character varying(30)", 30);
        AssertRequired(entity, "RunnerName", typeof(string), "character varying(100)", 100);
        AssertRequired(entity, "DistanceKm", typeof(double), "double precision");
        AssertRequired(entity, "ResultSeconds", typeof(decimal), "numeric(12,2)");
        AssertRequired(entity, "FinishSimMicroseconds", typeof(long), "bigint");
        AssertRequired(entity, "OfficialStartAtUtc", typeof(DateTime), "timestamp with time zone");
        AssertRequired(entity, "FinishedAtUtc", typeof(DateTime), "timestamp with time zone");
        AssertRequired(entity, "CommittedAtUtc", typeof(DateTime), "timestamp with time zone");
        AssertRequired(entity, "CommittedByUserId", typeof(Guid), "uuid");
        AssertRequired(entity, "Seed", typeof(int), "integer");
        AssertRequired(entity, "ExpectedCheckpointCount", typeof(int), "integer");
        AssertRequired(entity, "RecordedCheckpointCount", typeof(int), "integer");
        AssertRequired(entity, "Status", typeof(SimulationRunResultStatus), "character varying(20)", 20);
        AssertOptional(entity, "InvalidatedAtUtc", typeof(DateTime?), "timestamp with time zone");
        AssertOptional(entity, "InvalidatedByUserId", typeof(Guid?), "uuid");
        AssertOptional(entity, "InvalidationReason", typeof(string), "character varying(500)", 500);
        AssertOptional(entity, "SupersededAtUtc", typeof(DateTime?), "timestamp with time zone");
        AssertOptional(entity, "SupersededByResultId", typeof(Guid?), "uuid");
        AssertRequired(entity, "CreatedAtUtc", typeof(DateTime), "timestamp with time zone");
        AssertRequired(entity, "UpdatedAtUtc", typeof(DateTime), "timestamp with time zone");
    }

    [Fact]
    public void Checkpoint_history_columns_match_approved_nullability_lengths_and_postgresql_types()
    {
        using var db = CreateModelContext();
        var entity = RequireEntity<SimulationRunCheckpointHistory>(db);

        AssertRequired(entity, "Id", typeof(Guid), "uuid");
        AssertRequired(entity, "SimulationRunResultId", typeof(Guid), "uuid");
        AssertRequired(entity, "CheckpointExternalId", typeof(string), "character varying(64)", 64);
        AssertOptional(entity, "EventCheckpointId", typeof(Guid?), "uuid");
        AssertRequired(entity, "CheckpointName", typeof(string), "character varying(200)", 200);
        AssertRequired(entity, "CheckpointType", typeof(string), "character varying(20)", 20);
        AssertRequired(entity, "CheckpointKm", typeof(double), "double precision");
        AssertRequired(entity, "Sequence", typeof(int), "integer");
        AssertRequired(entity, "SimMicroseconds", typeof(long), "bigint");
        AssertRequired(entity, "PassedAtUtc", typeof(DateTime), "timestamp with time zone");
        AssertRequired(entity, "CreatedAtUtc", typeof(DateTime), "timestamp with time zone");

        Assert.DoesNotContain(entity.GetProperties().Select(p => p.Name), name =>
            name is "RunId" or "EventId" or "DistanceId" or "RegistrationId");
    }

    [Fact]
    public void Status_is_persisted_as_string_with_active_default()
    {
        using var db = CreateModelContext();
        var status = RequireEntity<SimulationRunResult>(db).FindProperty("Status")!;

        Assert.Equal(typeof(SimulationRunResultStatus), status.ClrType);
        Assert.Equal(typeof(string), status.GetProviderClrType());
        Assert.Equal("character varying(20)", status.GetColumnType());
        Assert.Equal("Active", status.GetDefaultValue()?.ToString());
        Assert.Equal(
            ["Active", "Invalidated", "Superseded"],
            Enum.GetNames<SimulationRunResultStatus>());
    }

    [Fact]
    public void Only_physical_fk_is_checkpoint_history_to_result_with_restrict()
    {
        using var db = CreateModelContext();
        var history = RequireEntity<SimulationRunCheckpointHistory>(db);
        var result = RequireEntity<SimulationRunResult>(db);

        var historyFks = history.GetForeignKeys().ToList();
        Assert.Single(historyFks);
        var fk = historyFks[0];
        Assert.Equal(["SimulationRunResultId"], fk.Properties.Select(p => p.Name));
        Assert.Equal(typeof(SimulationRunResult), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal("FK_sim_run_cp_hist_result", fk.GetConstraintName());

        Assert.Empty(result.GetForeignKeys());
        Assert.DoesNotContain(
            DesignModel(db).GetEntityTypes().SelectMany(e => e.GetForeignKeys()),
            candidate => candidate.PrincipalEntityType.ClrType == typeof(SimulationRunResult)
                         && candidate.DeclaringEntityType.ClrType != typeof(SimulationRunCheckpointHistory));
        Assert.DoesNotContain(
            history.GetForeignKeys(),
            candidate => candidate.Properties.Any(p => p.Name == "EventCheckpointId"));
        Assert.DoesNotContain(
            result.GetForeignKeys(),
            candidate => candidate.Properties.Any(p => p.Name == "SupersededByResultId"));
    }

    [Fact]
    public void History_entities_have_no_unexpected_shadow_properties()
    {
        using var db = CreateModelContext();

        Assert.DoesNotContain(RequireEntity<SimulationRunResult>(db).GetProperties(), p => p.IsShadowProperty());
        Assert.DoesNotContain(RequireEntity<SimulationRunCheckpointHistory>(db).GetProperties(), p => p.IsShadowProperty());
    }

    [Fact]
    public void Unique_and_query_indexes_match_approved_design()
    {
        using var db = CreateModelContext();
        var result = RequireEntity<SimulationRunResult>(db);
        var history = RequireEntity<SimulationRunCheckpointHistory>(db);

        AssertUnique(result, "UX_simulation_run_results_run_reg", ["RunId", "RegistrationId"], filter: null);
        AssertUnique(result, "UX_simulation_run_results_active_reg", ["RegistrationId"], "\"Status\" = 'Active'");
        AssertIndex(result, "IX_simulation_run_results_reg_committed", ["RegistrationId", "CommittedAtUtc"], unique: false);
        AssertIndex(result, "IX_simulation_run_results_evt_dist_cmt", ["EventId", "DistanceId", "CommittedAtUtc"], unique: false);

        var registrationCommitted = FindIndex(result, "IX_simulation_run_results_reg_committed");
        Assert.Equal([false, true], registrationCommitted.IsDescending);
        var eventDistanceCommitted = FindIndex(result, "IX_simulation_run_results_evt_dist_cmt");
        Assert.Equal([false, false, true], eventDistanceCommitted.IsDescending);

        AssertUnique(history, "UX_sim_run_cp_hist_result_extid", ["SimulationRunResultId", "CheckpointExternalId"], filter: null);
        AssertUnique(history, "UX_sim_run_cp_hist_result_seq", ["SimulationRunResultId", "Sequence"], filter: null);

        Assert.DoesNotContain(result.GetIndexes(), index =>
            index.Properties.Count == 1 && index.Properties[0].Name is "RunId" or "RegistrationId"
            && index.GetDatabaseName() != "UX_simulation_run_results_active_reg");
        Assert.DoesNotContain(result.GetIndexes(), index =>
            index.Properties.Select(p => p.Name).SequenceEqual(["RegistrationId"]) && !index.IsUnique);

        var resultIndexNames = result.GetIndexes().Select(i => i.GetDatabaseName()).ToList();
        var historyIndexNames = history.GetIndexes().Select(i => i.GetDatabaseName()).ToList();
        Assert.Equal(resultIndexNames.Count, resultIndexNames.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(historyIndexNames.Count, historyIndexNames.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(4, result.GetIndexes().Count());
        Assert.Equal(2, history.GetIndexes().Count());
    }

    [Fact]
    public void Check_constraints_cover_counts_timestamps_status_and_lifecycle()
    {
        using var db = CreateModelContext();
        var resultChecks = RequireEntity<SimulationRunResult>(db).GetCheckConstraints()
            .ToDictionary(c => c.Name!, c => c.Sql, StringComparer.Ordinal);
        var historyChecks = RequireEntity<SimulationRunCheckpointHistory>(db).GetCheckConstraints()
            .ToDictionary(c => c.Name!, c => c.Sql, StringComparer.Ordinal);

        Assert.Equal("\"ResultSeconds\" >= 0", resultChecks["CK_simulation_run_results_ResultSeconds"]);
        Assert.Equal("\"FinishSimMicroseconds\" >= 0", resultChecks["CK_simulation_run_results_FinishSimUs"]);
        Assert.Equal("\"DistanceKm\" > 0", resultChecks["CK_simulation_run_results_DistanceKm"]);
        Assert.Equal("\"ExpectedCheckpointCount\" >= 2", resultChecks["CK_simulation_run_results_ExpectedCpCount"]);
        Assert.Equal("\"RecordedCheckpointCount\" >= 0", resultChecks["CK_simulation_run_results_RecordedCpCount"]);
        Assert.Equal(
            "\"RecordedCheckpointCount\" <= \"ExpectedCheckpointCount\"",
            resultChecks["CK_simulation_run_results_RecordedLteExp"]);
        Assert.Equal(
            "\"FinishedAtUtc\" >= \"OfficialStartAtUtc\"",
            resultChecks["CK_simulation_run_results_FinishAfterStart"]);
        Assert.Equal(
            "\"Status\" IN ('Active', 'Invalidated', 'Superseded')",
            resultChecks["CK_simulation_run_results_Status"]);
        Assert.Equal(
            "\"SupersededByResultId\" IS NULL OR \"SupersededByResultId\" <> \"Id\"",
            resultChecks["CK_simulation_run_results_SupersedeSelf"]);

        Assert.Contains("\"Status\" <> 'Active'", resultChecks["CK_simulation_run_results_ActiveLife"]);
        Assert.Contains("\"InvalidatedAtUtc\" IS NULL", resultChecks["CK_simulation_run_results_ActiveLife"]);
        Assert.Contains("\"InvalidatedByUserId\" IS NULL", resultChecks["CK_simulation_run_results_ActiveLife"]);
        Assert.Contains("\"InvalidationReason\" IS NULL", resultChecks["CK_simulation_run_results_ActiveLife"]);
        Assert.Contains("\"SupersededAtUtc\" IS NULL", resultChecks["CK_simulation_run_results_ActiveLife"]);
        Assert.Contains("\"SupersededByResultId\" IS NULL", resultChecks["CK_simulation_run_results_ActiveLife"]);

        Assert.Contains("\"Status\" <> 'Invalidated'", resultChecks["CK_simulation_run_results_InvalidLife"]);
        Assert.Contains("\"InvalidatedAtUtc\" IS NOT NULL", resultChecks["CK_simulation_run_results_InvalidLife"]);
        Assert.Contains("\"SupersededAtUtc\" IS NULL", resultChecks["CK_simulation_run_results_InvalidLife"]);
        Assert.Contains("\"SupersededByResultId\" IS NULL", resultChecks["CK_simulation_run_results_InvalidLife"]);

        Assert.Contains("\"Status\" <> 'Superseded'", resultChecks["CK_simulation_run_results_SupersedeLife"]);
        Assert.Contains("\"SupersededAtUtc\" IS NOT NULL", resultChecks["CK_simulation_run_results_SupersedeLife"]);
        Assert.Contains("\"InvalidatedAtUtc\" IS NULL", resultChecks["CK_simulation_run_results_SupersedeLife"]);
        Assert.Contains("\"InvalidatedByUserId\" IS NULL", resultChecks["CK_simulation_run_results_SupersedeLife"]);
        Assert.Contains("\"InvalidationReason\" IS NULL", resultChecks["CK_simulation_run_results_SupersedeLife"]);
        Assert.DoesNotContain("\"SupersededByResultId\" IS NOT NULL", resultChecks["CK_simulation_run_results_SupersedeLife"]);

        Assert.Equal("\"SimMicroseconds\" >= 0", historyChecks["CK_sim_run_cp_hist_SimMicroseconds"]);
        Assert.Equal("\"Sequence\" >= 0", historyChecks["CK_sim_run_cp_hist_Sequence"]);
        Assert.Equal("\"CheckpointKm\" >= 0", historyChecks["CK_sim_run_cp_hist_CheckpointKm"]);
        Assert.Equal(12, resultChecks.Count);
        Assert.Equal(3, historyChecks.Count);
    }

    [Fact]
    public void Postgresql_identifiers_stay_within_63_characters()
    {
        using var db = CreateModelContext();
        var names = DesignModel(db).GetEntityTypes()
            .Where(e => e.ClrType == typeof(SimulationRunResult) || e.ClrType == typeof(SimulationRunCheckpointHistory))
            .SelectMany(entity =>
            {
                var table = entity.GetTableName()!;
                var pk = entity.FindPrimaryKey()!.GetName()!;
                var indexes = entity.GetIndexes().Select(i => i.GetDatabaseName()!);
                var checks = entity.GetCheckConstraints().Select(c => c.Name!);
                var fks = entity.GetForeignKeys().Select(fk => fk.GetConstraintName()!);
                return new[] { table, pk }.Concat(indexes).Concat(checks).Concat(fks);
            });

        Assert.All(names, name => Assert.True(name.Length <= 63, name));
    }

    [Fact]
    public void Model_does_not_introduce_simulation_runs_table()
    {
        using var db = CreateModelContext();
        Assert.DoesNotContain(DesignModel(db).GetEntityTypes().Select(e => e.GetTableName()), name => name == "simulation_runs");
        Assert.Null(DesignModel(db).FindEntityType("RaceDay.Modules.Event.Domain.Registrations.EventRegistration")!
            .FindProperty("SimulationRunId"));
    }

    private static EventDbContext CreateModelContext()
    {
        var options = new DbContextOptionsBuilder<EventDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=event_ef_model_tests;Username=ef_design;Password=ef_design")
            .Options;
        return new EventDbContext(options);
    }

    private static IModel DesignModel(EventDbContext db)
        => db.GetService<IDesignTimeModel>().Model;

    private static IReadOnlyEntityType RequireEntity<T>(EventDbContext db)
        => DesignModel(db).FindEntityType(typeof(T))
           ?? throw new InvalidOperationException($"Entity {typeof(T).Name} is not mapped.");

    private static void AssertRequired(
        IReadOnlyEntityType entity,
        string name,
        Type clrType,
        string columnType,
        int? maxLength = null)
    {
        var property = entity.FindProperty(name)!;
        Assert.Equal(clrType, property.ClrType);
        Assert.False(property.IsNullable);
        Assert.Equal(columnType, property.GetColumnType());
        if (maxLength is not null)
        {
            Assert.Equal(maxLength, property.GetMaxLength());
        }
    }

    private static void AssertOptional(
        IReadOnlyEntityType entity,
        string name,
        Type clrType,
        string columnType,
        int? maxLength = null)
    {
        var property = entity.FindProperty(name)!;
        Assert.Equal(clrType, property.ClrType);
        Assert.True(property.IsNullable);
        Assert.Equal(columnType, property.GetColumnType());
        if (maxLength is not null)
        {
            Assert.Equal(maxLength, property.GetMaxLength());
        }
    }

    private static IReadOnlyIndex FindIndex(IReadOnlyEntityType entity, string databaseName)
        => entity.GetIndexes().Single(index => index.GetDatabaseName() == databaseName);

    private static void AssertUnique(
        IReadOnlyEntityType entity,
        string databaseName,
        string[] properties,
        string? filter)
    {
        var index = FindIndex(entity, databaseName);
        Assert.True(index.IsUnique);
        Assert.Equal(properties, index.Properties.Select(p => p.Name));
        Assert.Equal(filter, index.GetFilter());
    }

    private static void AssertIndex(
        IReadOnlyEntityType entity,
        string databaseName,
        string[] properties,
        bool unique)
    {
        var index = FindIndex(entity, databaseName);
        Assert.Equal(unique, index.IsUnique);
        Assert.Equal(properties, index.Properties.Select(p => p.Name));
        Assert.Null(index.GetFilter());
    }
}
