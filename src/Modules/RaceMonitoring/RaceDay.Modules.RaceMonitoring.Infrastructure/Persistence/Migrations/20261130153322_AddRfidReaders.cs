using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRfidReaders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rfid_readers",
                schema: "race_monitoring",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReaderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckpointId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PairingCodeHash = table.Column<byte[]>(type: "bytea", nullable: true),
                    ServiceKeyHash = table.Column<byte[]>(type: "bytea", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PairedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rfid_readers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rfid_readers_EventId",
                schema: "race_monitoring",
                table: "rfid_readers",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_rfid_readers_PairingCodeHash",
                schema: "race_monitoring",
                table: "rfid_readers",
                column: "PairingCodeHash",
                unique: true,
                filter: "\"PairingCodeHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_rfid_readers_ReaderId",
                schema: "race_monitoring",
                table: "rfid_readers",
                column: "ReaderId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rfid_readers",
                schema: "race_monitoring");
        }
    }
}
