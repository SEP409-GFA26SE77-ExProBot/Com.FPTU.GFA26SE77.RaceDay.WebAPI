using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnifyRunnerCheckIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve the attendance state that the application exposed before this migration.
            migrationBuilder.Sql("""
                UPDATE event.event_registrations
                SET "CheckedInAtUtc" = "PresentAtUtc", "CheckedInByUserId" = "PresentByUserId"
                WHERE "RequiresTicketClaim" = TRUE;
                """);

            migrationBuilder.DropColumn(
                name: "PresentAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "PresentByUserId",
                schema: "event",
                table: "event_registrations");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PresentAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PresentByUserId",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE event.event_registrations
                SET "PresentAtUtc" = "CheckedInAtUtc", "PresentByUserId" = "CheckedInByUserId"
                WHERE "RequiresTicketClaim" = TRUE;
                """);
        }
    }
}
