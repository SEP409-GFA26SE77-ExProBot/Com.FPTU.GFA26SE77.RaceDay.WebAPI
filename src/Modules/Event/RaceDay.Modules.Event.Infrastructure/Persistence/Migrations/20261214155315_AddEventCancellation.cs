using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Idempotent: DB dev có thể đã chạy bản nháp 20261214112307_AddEventCancellation (đã gỡ khỏi code),
            // bản đó thêm 2 cột này và bảng event_cancel_refunds (hoàn tiền phía BTC — nay chuyển sang Finance/Manager).
            migrationBuilder.Sql(
                """
                ALTER TABLE event.race_events ADD COLUMN IF NOT EXISTS "CancellationReason" character varying(1000) NULL;
                ALTER TABLE event.race_events ADD COLUMN IF NOT EXISTS "CancelledAtUtc" timestamp with time zone NULL;
                DROP TABLE IF EXISTS event.event_cancel_refunds;
                DELETE FROM event."__EFMigrationsHistory" WHERE "MigrationId" = '20261214112307_AddEventCancellation';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancellationReason",
                schema: "event",
                table: "race_events");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                schema: "event",
                table: "race_events");
        }
    }
}
