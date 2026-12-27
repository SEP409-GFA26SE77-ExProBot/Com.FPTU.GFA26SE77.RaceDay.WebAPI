using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Photo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhotoOcrConfigAndTiming : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OcrCompletedAtUtc",
                schema: "photo",
                table: "photos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OcrDurationMs",
                schema: "photo",
                table: "photos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OcrStartedAtUtc",
                schema: "photo",
                table: "photos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ocr_configs",
                schema: "photo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ThresholdAuto = table.Column<double>(type: "double precision", nullable: false),
                    ThresholdReviewMin = table.Column<double>(type: "double precision", nullable: false),
                    WeightModel = table.Column<double>(type: "double precision", nullable: false),
                    WeightMatch = table.Column<double>(type: "double precision", nullable: false),
                    MatchAutoMin = table.Column<double>(type: "double precision", nullable: false),
                    MatchReviewMin = table.Column<double>(type: "double precision", nullable: false),
                    MatchBoostMax = table.Column<double>(type: "double precision", nullable: false),
                    AmbiguousPenalty = table.Column<double>(type: "double precision", nullable: false),
                    AmbiguousDelta = table.Column<double>(type: "double precision", nullable: false),
                    ReportSoftCap = table.Column<double>(type: "double precision", nullable: false),
                    WorkerMaxParallel = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocr_configs", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ocr_configs",
                schema: "photo");

            migrationBuilder.DropColumn(
                name: "OcrCompletedAtUtc",
                schema: "photo",
                table: "photos");

            migrationBuilder.DropColumn(
                name: "OcrDurationMs",
                schema: "photo",
                table: "photos");

            migrationBuilder.DropColumn(
                name: "OcrStartedAtUtc",
                schema: "photo",
                table: "photos");
        }
    }
}
