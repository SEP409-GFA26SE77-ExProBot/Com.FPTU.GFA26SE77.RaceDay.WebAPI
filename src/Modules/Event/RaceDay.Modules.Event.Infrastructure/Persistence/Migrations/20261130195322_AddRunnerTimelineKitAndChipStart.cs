using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRunnerTimelineKitAndChipStart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "KitCollectedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "KitCollectedByUserId",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitNotReceivedNote",
                schema: "event",
                table: "event_registrations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "KitNotReceivedReportedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartChipAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "event_registration_timeline",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Step = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_registration_timeline", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_registration_timeline_event_registrations_Registratio~",
                        column: x => x.RegistrationId,
                        principalSchema: "event",
                        principalTable: "event_registrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_registration_timeline_EventId_Step",
                schema: "event",
                table: "event_registration_timeline",
                columns: new[] { "EventId", "Step" });

            migrationBuilder.CreateIndex(
                name: "IX_event_registration_timeline_RegistrationId_OccurredAtUtc",
                schema: "event",
                table: "event_registration_timeline",
                columns: new[] { "RegistrationId", "OccurredAtUtc" });

            // Before this migration StartedAtUtc was the chip start and check-in meant the kit was handed over.
            migrationBuilder.Sql("""
                UPDATE event.event_registrations
                SET "StartChipAtUtc" = "StartedAtUtc"
                WHERE "StartedAtUtc" IS NOT NULL;

                UPDATE event.event_registrations
                SET "KitCollectedAtUtc" = "CheckedInAtUtc", "KitCollectedByUserId" = "CheckedInByUserId"
                WHERE "CheckedInAtUtc" IS NOT NULL;

                INSERT INTO event.event_registration_timeline ("Id", "RegistrationId", "EventId", "Step", "OccurredAtUtc", "ActorUserId", "Note")
                SELECT gen_random_uuid(), r."Id", r."EventId", 'Registered', r."CreatedAtUtc", r."UserId", NULL
                FROM event.event_registrations r
                UNION ALL
                SELECT gen_random_uuid(), r."Id", r."EventId", 'CheckedIn', r."CheckedInAtUtc", r."CheckedInByUserId", NULL
                FROM event.event_registrations r WHERE r."CheckedInAtUtc" IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), r."Id", r."EventId", 'KitCollected', r."CheckedInAtUtc", r."CheckedInByUserId", NULL
                FROM event.event_registrations r WHERE r."CheckedInAtUtc" IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), r."Id", r."EventId", 'StartChip', r."StartedAtUtc", NULL, NULL
                FROM event.event_registrations r WHERE r."StartedAtUtc" IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), r."Id", r."EventId", 'Finished', r."FinishedAtUtc", NULL, NULL
                FROM event.event_registrations r WHERE r."FinishedAtUtc" IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), c."RegistrationId", r."EventId", c."Status", c."ChangedAtUtc",
                       NULLIF(c."ChangedByUserId", '00000000-0000-0000-0000-000000000000'::uuid), c."Reason"
                FROM event.event_registration_race_status_changes c
                JOIN event.event_registrations r ON r."Id" = c."RegistrationId"
                WHERE c."Status" IN ('DNS', 'DNF', 'DQ') AND c."SimulationRunId" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "event_registration_timeline",
                schema: "event");

            migrationBuilder.DropColumn(
                name: "KitCollectedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitCollectedByUserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitNotReceivedNote",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitNotReceivedReportedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "StartChipAtUtc",
                schema: "event",
                table: "event_registrations");
        }
    }
}
