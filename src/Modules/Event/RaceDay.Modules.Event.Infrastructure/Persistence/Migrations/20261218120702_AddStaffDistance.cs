using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffDistance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DistanceId",
                schema: "event",
                table: "event_staff_members",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_staff_members_EventId_DistanceId",
                schema: "event",
                table: "event_staff_members",
                columns: new[] { "EventId", "DistanceId" });

            // Phân công cũ: cự ly suy ra từ vị trí chính dạng map:{distanceId}:{checkpointId}.
            migrationBuilder.Sql("""
                UPDATE event.event_staff_members
                SET "DistanceId" = split_part("StationId", ':', 2)::uuid
                WHERE "StationId" LIKE 'map:%'
                  AND split_part("StationId", ':', 2) ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_staff_members_EventId_DistanceId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropColumn(
                name: "DistanceId",
                schema: "event",
                table: "event_staff_members");
        }
    }
}
