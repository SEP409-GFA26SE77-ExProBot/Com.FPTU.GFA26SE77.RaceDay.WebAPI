using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketActivation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TicketActivatedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            // These tickets already showed (and emailed) their QR before activation existed: keep those QRs valid.
            migrationBuilder.Sql("""
                UPDATE event.event_registrations
                SET "TicketActivatedAtUtc" = now()
                WHERE "Status" IN ('Confirmed', 'Finished') AND "BibNumber" IS NOT NULL
                  AND ("RequiresTicketClaim" = FALSE OR "ParticipantUserId" IS NOT NULL);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TicketActivatedAtUtc",
                schema: "event",
                table: "event_registrations");
        }
    }
}
