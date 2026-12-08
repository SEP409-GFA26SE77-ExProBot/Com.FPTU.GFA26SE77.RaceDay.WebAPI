using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddComplaintCategoryAndEventPrizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "event",
                table: "event_complaints",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "other");

            migrationBuilder.AddColumn<string>(
                name: "DetailsJson",
                schema: "event",
                table: "event_complaints",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "event_prize_awards",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrizeTierId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunnerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RunnerEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    BibNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    DistanceName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Gender = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    PrizeTitle = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CashAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ItemReward = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BankName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    BankAccountNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    BankAccountHolder = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    BankNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    BankSubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaymentMethod = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    TransferReference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ReceiptUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PaidNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PaidAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaidByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RunnerConfirmedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RunnerConfirmNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AwardedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AwardedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_prize_awards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "event_prize_tiers",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: true),
                    GenderGroup = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CashAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ItemReward = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_prize_tiers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_EventId_Status",
                schema: "event",
                table: "event_prize_awards",
                columns: new[] { "EventId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_RegistrationId",
                schema: "event",
                table: "event_prize_awards",
                column: "RegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_RunnerUserId_Status",
                schema: "event",
                table: "event_prize_awards",
                columns: new[] { "RunnerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_tiers_EventId_SortOrder",
                schema: "event",
                table: "event_prize_tiers",
                columns: new[] { "EventId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "event_prize_awards",
                schema: "event");

            migrationBuilder.DropTable(
                name: "event_prize_tiers",
                schema: "event");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "event",
                table: "event_complaints");

            migrationBuilder.DropColumn(
                name: "DetailsJson",
                schema: "event",
                table: "event_complaints");
        }
    }
}
