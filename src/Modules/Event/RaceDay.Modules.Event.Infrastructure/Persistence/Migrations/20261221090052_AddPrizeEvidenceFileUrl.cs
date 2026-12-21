using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrizeEvidenceFileUrl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FileUrl",
                schema: "event",
                table: "prize_evidence",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_prize_evidence_FileUrl",
                schema: "event",
                table: "prize_evidence",
                column: "FileUrl",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_prize_evidence_FileUrl",
                schema: "event",
                table: "prize_evidence");

            migrationBuilder.DropColumn(
                name: "FileUrl",
                schema: "event",
                table: "prize_evidence");
        }
    }
}
