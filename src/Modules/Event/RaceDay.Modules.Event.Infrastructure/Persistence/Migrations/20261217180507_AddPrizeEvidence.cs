using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrizeEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LegacyPaid",
                schema: "event",
                table: "event_prize_awards",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE "event"."event_prize_awards" SET "LegacyPaid" = TRUE WHERE "Status" = 'Paid';
                """);

            migrationBuilder.CreateTable(
                name: "prize_evidence",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AwardId = table.Column<Guid>(type: "uuid", nullable: false),
                    UploaderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Attempt = table.Column<int>(type: "integer", nullable: false),
                    Purpose = table.Column<string>(type: "text", nullable: false),
                    ContentType = table.Column<string>(type: "text", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AttachedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prize_evidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_prize_evidence_event_prize_awards_AwardId",
                        column: x => x.AwardId,
                        principalSchema: "event",
                        principalTable: "event_prize_awards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prize_evidence_content",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prize_evidence_content", x => x.Id);
                    table.ForeignKey(
                        name: "FK_prize_evidence_content_prize_evidence_Id",
                        column: x => x.Id,
                        principalSchema: "event",
                        principalTable: "prize_evidence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_prize_evidence_AwardId_Attempt",
                schema: "event",
                table: "prize_evidence",
                columns: new[] { "AwardId", "Attempt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prize_evidence_content",
                schema: "event");

            migrationBuilder.DropTable(
                name: "prize_evidence",
                schema: "event");

            migrationBuilder.DropColumn(
                name: "LegacyPaid",
                schema: "event",
                table: "event_prize_awards");
        }
    }
}
