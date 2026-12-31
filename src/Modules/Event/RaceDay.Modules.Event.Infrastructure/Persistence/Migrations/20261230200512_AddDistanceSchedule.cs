using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Lịch riêng của từng cự ly: ngày xuất phát, ngày cut-off, khung check-in và lúc BTC bấm «Xuất phát = bây giờ».
    /// Dữ liệu cũ để trống = theo ngày và khung chung của giải.
    /// </summary>
    public partial class AddDistanceSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CheckInClosesAt",
                schema: "event",
                table: "event_distances",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CheckInOpensAt",
                schema: "event",
                table: "event_distances",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EndDate",
                schema: "event",
                table: "event_distances",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "StartDate",
                schema: "event",
                table: "event_distances",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAtUtc",
                schema: "event",
                table: "event_distances",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckInClosesAt",
                schema: "event",
                table: "event_distances");

            migrationBuilder.DropColumn(
                name: "CheckInOpensAt",
                schema: "event",
                table: "event_distances");

            migrationBuilder.DropColumn(
                name: "EndDate",
                schema: "event",
                table: "event_distances");

            migrationBuilder.DropColumn(
                name: "StartDate",
                schema: "event",
                table: "event_distances");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                schema: "event",
                table: "event_distances");
        }
    }
}
