using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ResultSeconds lưu tới phần trăm giây (bigint → numeric(12,2)).
    /// Cự ly chưa công bố: tính lại phần lẻ từ giờ chip start/finish đã lưu. Cự ly đã công bố giữ nguyên số cũ,
    /// vì hạng và giải thưởng đã trao dựa trên số đó.
    /// </summary>
    [DbContext(typeof(EventDbContext))]
    [Migration("20261229200000_StoreResultHundredths")]
    public partial class StoreResultHundredths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE event.event_registrations
                    ALTER COLUMN "ResultSeconds" TYPE numeric(12,2);
                ALTER TABLE event.simulation_run_results
                    ALTER COLUMN "ResultSeconds" TYPE numeric(12,2);

                UPDATE event.event_registrations AS r
                SET "ResultSeconds" = ROUND(EXTRACT(EPOCH FROM (r."FinishedAtUtc" - r."StartChipAtUtc"))::numeric, 2)
                FROM event.event_distances AS d
                WHERE d."Id" = r."DistanceId"
                  AND NOT d."ResultsPublished"
                  AND r."FinishedAtUtc" >= r."StartChipAtUtc"
                  AND r."ResultSeconds" = ROUND(EXTRACT(EPOCH FROM (r."FinishedAtUtc" - r."StartChipAtUtc"))::numeric, 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE event.event_registrations
                    ALTER COLUMN "ResultSeconds" TYPE bigint USING ROUND("ResultSeconds")::bigint;
                ALTER TABLE event.simulation_run_results
                    ALTER COLUMN "ResultSeconds" TYPE bigint USING ROUND("ResultSeconds")::bigint;
                """);
        }
    }
}
