using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddManualRefundTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountHolderName",
                schema: "finance",
                table: "refund_requests",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountNumber",
                schema: "finance",
                table: "refund_requests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAtUtc",
                schema: "finance",
                table: "refund_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedBy",
                schema: "finance",
                table: "refund_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankName",
                schema: "finance",
                table: "refund_requests",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptUrl",
                schema: "finance",
                table: "refund_requests",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TransferredAtUtc",
                schema: "finance",
                table: "refund_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TransferredBy",
                schema: "finance",
                table: "refund_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundPending",
                schema: "finance",
                table: "event_ledgers",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccountHolderName",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "AccountNumber",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "ApprovedAtUtc",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "BankName",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "ReceiptUrl",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "TransferredAtUtc",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "TransferredBy",
                schema: "finance",
                table: "refund_requests");

            migrationBuilder.DropColumn(
                name: "RefundPending",
                schema: "finance",
                table: "event_ledgers");
        }
    }
}
