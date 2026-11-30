using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSuspensionAppealsReportsAndStaffTiming : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BibNumber",
                schema: "event",
                table: "event_complaints",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                schema: "event",
                table: "event_complaints",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Runner");

            migrationBuilder.CreateTable(
                name: "event_reports",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReporterEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Content = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvidenceLinksJson = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ManagerNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    HandledByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    HandledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_reports_race_events_EventId",
                        column: x => x.EventId,
                        principalSchema: "event",
                        principalTable: "race_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "event_suspensions",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SuspendedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuspendedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LiftedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LiftedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_suspensions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_suspensions_race_events_EventId",
                        column: x => x.EventId,
                        principalSchema: "event",
                        principalTable: "race_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "event_suspension_appeals",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SuspensionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvidenceLinksJson = table.Column<string>(type: "jsonb", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_suspension_appeals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_suspension_appeals_event_suspensions_SuspensionId",
                        column: x => x.SuspensionId,
                        principalSchema: "event",
                        principalTable: "event_suspensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_reports_EventId_ReporterUserId",
                schema: "event",
                table: "event_reports",
                columns: new[] { "EventId", "ReporterUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_event_reports_Status_CreatedAtUtc",
                schema: "event",
                table: "event_reports",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_event_suspension_appeals_EventId_SubmittedAtUtc",
                schema: "event",
                table: "event_suspension_appeals",
                columns: new[] { "EventId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_event_suspension_appeals_pending",
                schema: "event",
                table: "event_suspension_appeals",
                column: "SuspensionId",
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_event_suspensions_EventId_Status",
                schema: "event",
                table: "event_suspensions",
                columns: new[] { "EventId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "event_reports",
                schema: "event");

            migrationBuilder.DropTable(
                name: "event_suspension_appeals",
                schema: "event");

            migrationBuilder.DropTable(
                name: "event_suspensions",
                schema: "event");

            migrationBuilder.DropColumn(
                name: "BibNumber",
                schema: "event",
                table: "event_complaints");

            migrationBuilder.DropColumn(
                name: "Source",
                schema: "event",
                table: "event_complaints");
        }
    }
}
