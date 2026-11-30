using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKitPickup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "KitPickupClosesAt",
                schema: "event",
                table: "race_events",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitPickupLocation",
                schema: "event",
                table: "race_events",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "KitPickupOpensAt",
                schema: "event",
                table: "race_events",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitOutsideWindowReason",
                schema: "event",
                table: "event_registrations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitProxyIdNumber",
                schema: "event",
                table: "event_registrations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitProxyName",
                schema: "event",
                table: "event_registrations",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "KitPickupClosesAt",
                schema: "event",
                table: "race_events");

            migrationBuilder.DropColumn(
                name: "KitPickupLocation",
                schema: "event",
                table: "race_events");

            migrationBuilder.DropColumn(
                name: "KitPickupOpensAt",
                schema: "event",
                table: "race_events");

            migrationBuilder.DropColumn(
                name: "KitOutsideWindowReason",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitProxyIdNumber",
                schema: "event",
                table: "event_registrations");

            migrationBuilder.DropColumn(
                name: "KitProxyName",
                schema: "event",
                table: "event_registrations");
        }
    }
}
