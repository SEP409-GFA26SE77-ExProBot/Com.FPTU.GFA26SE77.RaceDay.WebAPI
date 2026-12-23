using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKitReceiptPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "KitPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "KitPhotoKey",
                schema: "event",
                table: "event_registrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_registrations_KitPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations",
                column: "KitPhotoExpiresAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_registrations_KitPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitPhotoExpiresAtUtc",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitPhotoKey",
                schema: "event",
                table: "event_registrations");
        }
    }
}
