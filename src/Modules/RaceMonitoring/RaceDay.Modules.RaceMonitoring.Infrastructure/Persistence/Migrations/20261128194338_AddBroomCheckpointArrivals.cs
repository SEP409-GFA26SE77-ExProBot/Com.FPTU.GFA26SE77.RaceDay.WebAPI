using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBroomCheckpointArrivals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CheckpointId",
                schema: "race_monitoring",
                table: "staff_incidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DistanceId",
                schema: "race_monitoring",
                table: "staff_incidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DnfAppliedAtUtc",
                schema: "race_monitoring",
                table: "staff_incidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DnfCount",
                schema: "race_monitoring",
                table: "staff_incidents",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_staff_incidents_broom_checkpoint",
                schema: "race_monitoring",
                table: "staff_incidents",
                columns: new[] { "EventId", "CheckpointId" },
                unique: true,
                filter: "\"Kind\" = 'BroomCheckpoint'");

            migrationBuilder.CreateIndex(
                name: "IX_staff_incidents_broom_pending_dnf",
                schema: "race_monitoring",
                table: "staff_incidents",
                column: "OccurredAtUtc",
                filter: "\"Kind\" = 'BroomCheckpoint' AND \"DnfAppliedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_staff_incidents_broom_checkpoint",
                schema: "race_monitoring",
                table: "staff_incidents");

            migrationBuilder.DropIndex(
                name: "IX_staff_incidents_broom_pending_dnf",
                schema: "race_monitoring",
                table: "staff_incidents");

            migrationBuilder.DropColumn(
                name: "CheckpointId",
                schema: "race_monitoring",
                table: "staff_incidents");

            migrationBuilder.DropColumn(
                name: "DistanceId",
                schema: "race_monitoring",
                table: "staff_incidents");

            migrationBuilder.DropColumn(
                name: "DnfAppliedAtUtc",
                schema: "race_monitoring",
                table: "staff_incidents");

            migrationBuilder.DropColumn(
                name: "DnfCount",
                schema: "race_monitoring",
                table: "staff_incidents");
        }
    }
}
