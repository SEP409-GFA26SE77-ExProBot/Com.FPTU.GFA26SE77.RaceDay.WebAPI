using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Payment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GroupPaymentPendingUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dữ liệu cũ: nếu 1 nhóm có nhiều đơn cha Pending (lỗi tạo link trùng), giữ đơn mới nhất,
            // các đơn còn lại (và đơn con của chúng) chuyển Expired để tạo được unique index.
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "ReferenceId" ORDER BY "CreatedAtUtc" DESC) AS rn
                    FROM payment.payments
                    WHERE "Purpose" = 'RegistrationGroup' AND "Status" = 'Pending' AND "ParentPaymentId" IS NULL
                ), stale AS (SELECT "Id" FROM ranked WHERE rn > 1)
                UPDATE payment.payments p
                SET "Status" = 'Expired', "UpdatedAtUtc" = now()
                WHERE p."Status" = 'Pending'
                  AND (p."Id" IN (SELECT "Id" FROM stale) OR p."ParentPaymentId" IN (SELECT "Id" FROM stale));
                """);

            migrationBuilder.CreateIndex(
                name: "UX_payments_group_pending_reference",
                schema: "payment",
                table: "payments",
                column: "ReferenceId",
                unique: true,
                filter: "\"Purpose\" = 'RegistrationGroup' AND \"Status\" = 'Pending' AND \"ParentPaymentId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_payments_group_pending_reference",
                schema: "payment",
                table: "payments");
        }
    }
}
