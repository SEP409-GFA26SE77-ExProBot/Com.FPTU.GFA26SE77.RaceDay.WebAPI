using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSimulationRunHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "simulation_run_results",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BibNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RunnerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DistanceKm = table.Column<double>(type: "double precision", nullable: false),
                    ResultSeconds = table.Column<long>(type: "bigint", nullable: false),
                    FinishSimMicroseconds = table.Column<long>(type: "bigint", nullable: false),
                    OfficialStartAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CommittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CommittedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seed = table.Column<int>(type: "integer", nullable: false),
                    ExpectedCheckpointCount = table.Column<int>(type: "integer", nullable: false),
                    RecordedCheckpointCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Active"),
                    InvalidatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InvalidatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvalidationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SupersededAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SupersededByResultId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_simulation_run_results", x => x.Id);
                    table.CheckConstraint("CK_simulation_run_results_ActiveLife", "\"Status\" <> 'Active' OR (\r\n    \"InvalidatedAtUtc\" IS NULL\r\n    AND \"InvalidatedByUserId\" IS NULL\r\n    AND \"InvalidationReason\" IS NULL\r\n    AND \"SupersededAtUtc\" IS NULL\r\n    AND \"SupersededByResultId\" IS NULL)");
                    table.CheckConstraint("CK_simulation_run_results_DistanceKm", "\"DistanceKm\" > 0");
                    table.CheckConstraint("CK_simulation_run_results_ExpectedCpCount", "\"ExpectedCheckpointCount\" >= 2");
                    table.CheckConstraint("CK_simulation_run_results_FinishAfterStart", "\"FinishedAtUtc\" >= \"OfficialStartAtUtc\"");
                    table.CheckConstraint("CK_simulation_run_results_FinishSimUs", "\"FinishSimMicroseconds\" >= 0");
                    table.CheckConstraint("CK_simulation_run_results_InvalidLife", "\"Status\" <> 'Invalidated' OR (\r\n    \"InvalidatedAtUtc\" IS NOT NULL\r\n    AND \"SupersededAtUtc\" IS NULL\r\n    AND \"SupersededByResultId\" IS NULL)");
                    table.CheckConstraint("CK_simulation_run_results_RecordedCpCount", "\"RecordedCheckpointCount\" >= 0");
                    table.CheckConstraint("CK_simulation_run_results_RecordedLteExp", "\"RecordedCheckpointCount\" <= \"ExpectedCheckpointCount\"");
                    table.CheckConstraint("CK_simulation_run_results_ResultSeconds", "\"ResultSeconds\" >= 0");
                    table.CheckConstraint("CK_simulation_run_results_Status", "\"Status\" IN ('Active', 'Invalidated', 'Superseded')");
                    table.CheckConstraint("CK_simulation_run_results_SupersedeLife", "\"Status\" <> 'Superseded' OR (\r\n    \"SupersededAtUtc\" IS NOT NULL\r\n    AND \"InvalidatedAtUtc\" IS NULL\r\n    AND \"InvalidatedByUserId\" IS NULL\r\n    AND \"InvalidationReason\" IS NULL)");
                    table.CheckConstraint("CK_simulation_run_results_SupersedeSelf", "\"SupersededByResultId\" IS NULL OR \"SupersededByResultId\" <> \"Id\"");
                });

            migrationBuilder.CreateTable(
                name: "simulation_run_checkpoint_history",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SimulationRunResultId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckpointExternalId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EventCheckpointId = table.Column<Guid>(type: "uuid", nullable: true),
                    CheckpointName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CheckpointType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CheckpointKm = table.Column<double>(type: "double precision", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    SimMicroseconds = table.Column<long>(type: "bigint", nullable: false),
                    PassedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_simulation_run_checkpoint_history", x => x.Id);
                    table.CheckConstraint("CK_sim_run_cp_hist_CheckpointKm", "\"CheckpointKm\" >= 0");
                    table.CheckConstraint("CK_sim_run_cp_hist_Sequence", "\"Sequence\" >= 0");
                    table.CheckConstraint("CK_sim_run_cp_hist_SimMicroseconds", "\"SimMicroseconds\" >= 0");
                    table.ForeignKey(
                        name: "FK_sim_run_cp_hist_result",
                        column: x => x.SimulationRunResultId,
                        principalSchema: "event",
                        principalTable: "simulation_run_results",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_sim_run_cp_hist_result_extid",
                schema: "event",
                table: "simulation_run_checkpoint_history",
                columns: new[] { "SimulationRunResultId", "CheckpointExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_sim_run_cp_hist_result_seq",
                schema: "event",
                table: "simulation_run_checkpoint_history",
                columns: new[] { "SimulationRunResultId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_simulation_run_results_evt_dist_cmt",
                schema: "event",
                table: "simulation_run_results",
                columns: new[] { "EventId", "DistanceId", "CommittedAtUtc" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_simulation_run_results_reg_committed",
                schema: "event",
                table: "simulation_run_results",
                columns: new[] { "RegistrationId", "CommittedAtUtc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "UX_simulation_run_results_active_reg",
                schema: "event",
                table: "simulation_run_results",
                column: "RegistrationId",
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "UX_simulation_run_results_run_reg",
                schema: "event",
                table: "simulation_run_results",
                columns: new[] { "RunId", "RegistrationId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "simulation_run_checkpoint_history",
                schema: "event");

            migrationBuilder.DropTable(
                name: "simulation_run_results",
                schema: "event");
        }
    }
}
