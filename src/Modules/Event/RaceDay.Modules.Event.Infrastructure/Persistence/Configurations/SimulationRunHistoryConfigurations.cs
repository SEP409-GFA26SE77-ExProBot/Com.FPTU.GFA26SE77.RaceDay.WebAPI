using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RaceDay.Modules.Event.Domain.Simulation;

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Configurations;

public sealed class SimulationRunResultConfiguration : IEntityTypeConfiguration<SimulationRunResult>
{
    public void Configure(EntityTypeBuilder<SimulationRunResult> builder)
    {
        builder.ToTable("simulation_run_results", table =>
        {
            table.HasCheckConstraint(
                "CK_simulation_run_results_ResultSeconds",
                "\"ResultSeconds\" >= 0");
            table.HasCheckConstraint(
                "CK_simulation_run_results_FinishSimUs",
                "\"FinishSimMicroseconds\" >= 0");
            table.HasCheckConstraint(
                "CK_simulation_run_results_DistanceKm",
                "\"DistanceKm\" > 0");
            table.HasCheckConstraint(
                "CK_simulation_run_results_ExpectedCpCount",
                "\"ExpectedCheckpointCount\" >= 2");
            table.HasCheckConstraint(
                "CK_simulation_run_results_RecordedCpCount",
                "\"RecordedCheckpointCount\" >= 0");
            table.HasCheckConstraint(
                "CK_simulation_run_results_RecordedLteExp",
                "\"RecordedCheckpointCount\" <= \"ExpectedCheckpointCount\"");
            table.HasCheckConstraint(
                "CK_simulation_run_results_FinishAfterStart",
                "\"FinishedAtUtc\" >= \"OfficialStartAtUtc\"");
            table.HasCheckConstraint(
                "CK_simulation_run_results_Status",
                "\"Status\" IN ('Active', 'Invalidated', 'Superseded')");
            table.HasCheckConstraint(
                "CK_simulation_run_results_SupersedeSelf",
                "\"SupersededByResultId\" IS NULL OR \"SupersededByResultId\" <> \"Id\"");
            table.HasCheckConstraint(
                "CK_simulation_run_results_ActiveLife",
                """
                "Status" <> 'Active' OR (
                    "InvalidatedAtUtc" IS NULL
                    AND "InvalidatedByUserId" IS NULL
                    AND "InvalidationReason" IS NULL
                    AND "SupersededAtUtc" IS NULL
                    AND "SupersededByResultId" IS NULL)
                """);
            table.HasCheckConstraint(
                "CK_simulation_run_results_InvalidLife",
                """
                "Status" <> 'Invalidated' OR (
                    "InvalidatedAtUtc" IS NOT NULL
                    AND "SupersededAtUtc" IS NULL
                    AND "SupersededByResultId" IS NULL)
                """);
            table.HasCheckConstraint(
                "CK_simulation_run_results_SupersedeLife",
                """
                "Status" <> 'Superseded' OR (
                    "SupersededAtUtc" IS NOT NULL
                    AND "InvalidatedAtUtc" IS NULL
                    AND "InvalidatedByUserId" IS NULL
                    AND "InvalidationReason" IS NULL)
                """);
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_simulation_run_results");

        builder.Property(x => x.BibNumber)
            .HasMaxLength(SimulationRunResult.BibNumberMaxLength)
            .IsRequired();
        builder.Property(x => x.RunnerName)
            .HasMaxLength(SimulationRunResult.RunnerNameMaxLength)
            .IsRequired();
        builder.Property(x => x.DistanceKm)
            .HasColumnType("double precision");
        builder.Property(x => x.ResultSeconds)
            .HasColumnType("numeric(12,2)");
        builder.Property(x => x.FinishSimMicroseconds)
            .HasColumnType("bigint");
        builder.Property(x => x.OfficialStartAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.FinishedAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.CommittedAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(SimulationRunResult.StatusMaxLength)
            .HasDefaultValue(SimulationRunResultStatus.Active)
            .IsRequired();
        builder.Property(x => x.InvalidatedAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.InvalidationReason)
            .HasMaxLength(SimulationRunResult.InvalidationReasonMaxLength);
        builder.Property(x => x.SupersededAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnType("timestamp with time zone");

        builder.HasIndex(x => new { x.RunId, x.RegistrationId })
            .IsUnique()
            .HasDatabaseName("UX_simulation_run_results_run_reg");
        builder.HasIndex(x => x.RegistrationId)
            .IsUnique()
            .HasFilter("\"Status\" = 'Active'")
            .HasDatabaseName("UX_simulation_run_results_active_reg");
        builder.HasIndex(x => new { x.RegistrationId, x.CommittedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_simulation_run_results_reg_committed");
        builder.HasIndex(x => new { x.EventId, x.DistanceId, x.CommittedAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_simulation_run_results_evt_dist_cmt");

        builder.Ignore(x => x.DomainEvents);
    }
}

public sealed class SimulationRunCheckpointHistoryConfiguration
    : IEntityTypeConfiguration<SimulationRunCheckpointHistory>
{
    public void Configure(EntityTypeBuilder<SimulationRunCheckpointHistory> builder)
    {
        builder.ToTable("simulation_run_checkpoint_history", table =>
        {
            table.HasCheckConstraint(
                "CK_sim_run_cp_hist_SimMicroseconds",
                "\"SimMicroseconds\" >= 0");
            table.HasCheckConstraint(
                "CK_sim_run_cp_hist_Sequence",
                "\"Sequence\" >= 0");
            table.HasCheckConstraint(
                "CK_sim_run_cp_hist_CheckpointKm",
                "\"CheckpointKm\" >= 0");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_simulation_run_checkpoint_history");

        builder.Property(x => x.CheckpointExternalId)
            .HasMaxLength(SimulationRunCheckpointHistory.CheckpointExternalIdMaxLength)
            .IsRequired();
        builder.Property(x => x.CheckpointName)
            .HasMaxLength(SimulationRunCheckpointHistory.CheckpointNameMaxLength)
            .IsRequired();
        builder.Property(x => x.CheckpointType)
            .HasMaxLength(SimulationRunCheckpointHistory.CheckpointTypeMaxLength)
            .IsRequired();
        builder.Property(x => x.CheckpointKm)
            .HasColumnType("double precision");
        builder.Property(x => x.SimMicroseconds)
            .HasColumnType("bigint");
        builder.Property(x => x.PassedAtUtc)
            .HasColumnType("timestamp with time zone");
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("timestamp with time zone");

        builder.HasIndex(x => new { x.SimulationRunResultId, x.CheckpointExternalId })
            .IsUnique()
            .HasDatabaseName("UX_sim_run_cp_hist_result_extid");
        builder.HasIndex(x => new { x.SimulationRunResultId, x.Sequence })
            .IsUnique()
            .HasDatabaseName("UX_sim_run_cp_hist_result_seq");

        builder.HasOne<SimulationRunResult>()
            .WithMany()
            .HasForeignKey(x => x.SimulationRunResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_sim_run_cp_hist_result")
            .IsRequired();

        builder.Ignore(x => x.DomainEvents);
    }
}
