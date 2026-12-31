using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Trạng thái giải «InProgress» (cột Status là chuỗi nên không cần đổi kiểu) và mốc kết thúc của cự ly.
    /// Hạn đăng ký của giải chưa duyệt được tính lại theo ngày thi đấu; giải đã duyệt giữ hạn đã công bố.
    /// </summary>
    public partial class AddRaceInProgressAndDistanceFinish : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinishedAtUtc",
                schema: "event",
                table: "event_distances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE event.event_distances
                SET "FinishedAtUtc" = "ResultsPublishedAtUtc"
                WHERE "ResultsPublished";

                UPDATE event.race_events
                SET "RegistrationClosesAtUtc" = LEAST(
                    ("EventDate"::timestamp AT TIME ZONE 'Asia/Ho_Chi_Minh') - INTERVAL '1 second',
                    "PackageExpiresAtUtc")
                WHERE "Status" IN ('Draft', 'Rejected', 'PendingApproval')
                  AND "RegistrationOpensAtUtc" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE event.race_events SET "Status" = 'Closed' WHERE "Status" = 'InProgress';
                """);

            migrationBuilder.DropColumn(
                name: "FinishedAtUtc",
                schema: "event",
                table: "event_distances");
        }
    }
}
