using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupTicketClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimExpiresAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimQueuedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimRetryAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimSentAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ParticipantUserId",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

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

            migrationBuilder.AddColumn<string>(
                name: "RecipientEmailNormalized",
                schema: "event",
                table: "event_registrations",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresTicketClaim",
                schema: "event",
                table: "event_registrations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "TicketRevision",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TicketSuspended",
                schema: "event",
                table: "event_registrations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_ClaimQueuedAtUtc",
                schema: "event",
                table: "event_registrations",
                column: "ClaimQueuedAtUtc",
                filter: "\"ClaimQueuedAtUtc\" IS NOT NULL AND \"ClaimSentAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_EventId_ParticipantUserId",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "ParticipantUserId" },
                unique: true,
                filter: "\"Status\" NOT IN ('Rejected', 'Cancelled') AND \"ParticipantUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_EventId_RecipientEmailNormalized",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "RecipientEmailNormalized" },
                unique: true,
                filter: "\"Status\" NOT IN ('Rejected', 'Cancelled') AND \"RecipientEmailNormalized\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_event_registrations_claim_id",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "IdNumberNormalized" },
                unique: true,
                filter: "\"Status\" NOT IN ('Rejected', 'Cancelled') AND \"RecipientEmailNormalized\" IS NOT NULL AND \"IdNumberNormalized\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_registrations_ClaimQueuedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropIndex(
                name: "IX_event_registrations_EventId_ParticipantUserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropIndex(
                name: "IX_event_registrations_EventId_RecipientEmailNormalized",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropIndex(
                name: "UX_event_registrations_claim_id",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ClaimExpiresAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ClaimQueuedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ClaimRetryAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ClaimSentAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ClaimedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "ParticipantUserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "PresentAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "PresentByUserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "RecipientEmailNormalized",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "RequiresTicketClaim",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "TicketRevision",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "TicketSuspended",
                schema: "event",
                table: "event_registrations");
        }
    }
}
