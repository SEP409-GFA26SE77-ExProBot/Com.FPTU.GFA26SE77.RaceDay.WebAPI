using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistrationGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_registrations_EventId_DistanceId_UserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.AddColumn<Guid>(
                name: "GroupId",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdNumberNormalized",
                schema: "event",
                table: "event_registrations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProxy",
                schema: "event",
                table: "event_registrations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Backfill CCCD chuẩn hoá cho đơn cũ (bỏ khoảng trắng, dấu chấm, gạch nối; viết hoa) — khớp RunnerIdNumber.Normalize.
            migrationBuilder.Sql("""
                UPDATE event.event_registrations
                SET "IdNumberNormalized" = NULLIF(UPPER(REGEXP_REPLACE("IdNumber", '[[:space:].-]', '', 'g')), '')
                WHERE "IdNumber" IS NOT NULL;
                """);

            migrationBuilder.CreateTable(
                name: "registration_groups",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MemberCount = table.Column<int>(type: "integer", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registration_groups", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_EventId_DistanceId_UserId",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "DistanceId", "UserId" },
                unique: true,
                filter: "\"Status\" NOT IN ('Rejected', 'Cancelled') AND \"IsProxy\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_EventId_IdNumberNormalized",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "IdNumberNormalized" });

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_GroupId",
                schema: "event",
                table: "event_registrations",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_registration_groups_OwnerUserId_EventId",
                schema: "event",
                table: "registration_groups",
                columns: new[] { "OwnerUserId", "EventId" });

            migrationBuilder.AddForeignKey(
                name: "FK_event_registrations_registration_groups_GroupId",
                schema: "event",
                table: "event_registrations",
                column: "GroupId",
                principalSchema: "event",
                principalTable: "registration_groups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_event_registrations_registration_groups_GroupId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropTable(
                name: "registration_groups",
                schema: "event");

            migrationBuilder.DropIndex(
                name: "IX_event_registrations_EventId_DistanceId_UserId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropIndex(
                name: "IX_event_registrations_EventId_IdNumberNormalized",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropIndex(
                name: "IX_event_registrations_GroupId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "GroupId",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "IdNumberNormalized",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "IsProxy",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_EventId_DistanceId_UserId",
                schema: "event",
                table: "event_registrations",
                columns: new[] { "EventId", "DistanceId", "UserId" },
                unique: true,
                filter: "\"Status\" NOT IN ('Rejected', 'Cancelled')");
        }
    }
}
