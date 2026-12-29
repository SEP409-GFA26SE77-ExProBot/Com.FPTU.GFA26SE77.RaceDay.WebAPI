using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKitSupportResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KitSupportOutcome",
                schema: "event",
                table: "event_registrations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "KitSupportPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "KitSupportPhotoKey",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitSupportResolutionNote",
                schema: "event",
                table: "event_registrations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "KitSupportResolvedAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitSupportResolvedByName",
                schema: "event",
                table: "event_registrations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "KitSupportResolvedByUserId",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_KitSupportPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations",
                column: "KitSupportPhotoExpiresAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_registrations_KitSupportPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportOutcome",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportPhotoKey",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportResolutionNote",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportResolvedAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportResolvedByName",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitSupportResolvedByUserId",
                schema: "event",
                table: "event_registrations");
        }
    }
}
