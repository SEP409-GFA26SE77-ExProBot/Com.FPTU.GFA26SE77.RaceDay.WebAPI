using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Giải của vé nhóm từng được ghi cho người mua vé (UserId). Chuyển về tài khoản VĐV đã nhận vé.
    /// </summary>
    public partial class FixGroupTicketPrizeOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE event.event_prize_awards AS a
                SET "RunnerUserId" = r."ParticipantUserId"
                FROM event.event_registrations AS r
                WHERE r."Id" = a."RegistrationId"
                  AND r."RequiresTicketClaim"
                  AND r."ParticipantUserId" IS NOT NULL
                  AND a."RunnerUserId" <> r."ParticipantUserId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Chỉ sửa dữ liệu sai, không khôi phục lại chủ giải cũ.
        }
    }
}
